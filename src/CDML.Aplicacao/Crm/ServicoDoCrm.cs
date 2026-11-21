using System.Globalization;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Crm;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Crm;

/// <summary>
/// O núcleo do CRM (dono, 21/11/2026): contatos (pacientes e leads), funil configurável, linha do tempo e a confirmação de
/// consulta. A agenda não precisa saber do CRM: o que ela fez já fica gravado no agendamento (marcado, confirmado, chegou,
/// faltou, cancelado) e <see cref="SincronizarAsync"/> traz cada fato uma vez só (chave "ag:{id}:{fato}") e anda a etapa pelo
/// gatilho dela. O envio é pela porta <see cref="IEnvioDeMensagemDoCrm"/> (simulada sem chave). Nunca dado de saúde.
/// </summary>
public sealed class ServicoDoCrm(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario, IEnvioDeMensagemDoCrm envio)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDoCrm
{
    /// <summary>Até quando a agenda é trazida na lista geral (para trás); a de cada paciente vem inteira.</summary>
    public const int DiasDaAgendaNaLista = 120;

    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<PainelDoCrm> PainelAsync(FiltroDoCrm? filtro = null, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoCrm.Ver);
        filtro ??= new FiltroDoCrm();
        if (Usuario.Pode(PermissoesDoCrm.Operar))
        {
            await SincronizarInternoAsync(null, ct).ConfigureAwait(false);
        }

        var etapas = await EtapasAsync(ct).ConfigureAwait(false);
        var contatos = await Dados.ListarAsync(Dados.Ler<ContatoDoCrm>(), ct).ConfigureAwait(false);
        var lista = await NaListaAsync(contatos, etapas, ct).ConfigureAwait(false);
        var contagem = lista.GroupBy(c => c.EtapaId).ToDictionary(g => g.Key, g => g.Count());
        var busca = filtro.Busca?.Trim();
        var filtrada = lista.Where(c => filtro.EtapaId is null || c.EtapaId == filtro.EtapaId)
            .Where(c => string.IsNullOrEmpty(busca) || c.Nome.Contains(busca, StringComparison.OrdinalIgnoreCase)
                || (c.Telefone?.Contains(new string(busca.Where(char.IsAsciiDigit).ToArray()) is { Length: > 0 } d ? d : "\u0001", StringComparison.Ordinal) ?? false)
                || c.Etiquetas.Any(t => t.Contains(busca, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(c => c.PosicaoNoFunil).ThenByDescending(c => c.UltimoContato ?? c.EtapaDesde).ToList();
        return new PainelDoCrm(etapas.Select(e => new EtapaNaTela(e.Id, e.Nome, e.Ordem, e.Gatilho, e.Ativa, contagem.GetValueOrDefault(e.Id))).ToList(),
            filtrada, envio.Simulado);
    }

    public async Task<ContatoDetalhado?> ContatoAsync(Guid contatoId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoCrm.Ver);
        var c = await Dados.PrimeiroAsync(Dados.Ler<ContatoDoCrm>().Where(x => x.Id == contatoId), ct).ConfigureAwait(false);
        return c is null ? null : await DetalharAsync(c, ct).ConfigureAwait(false);
    }

    public async Task<ContatoDetalhado?> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoCrm.Ver);
        if (Usuario.Pode(PermissoesDoCrm.Operar))
        {
            await SincronizarInternoAsync([pacienteId], ct, criarSemAgenda: true).ConfigureAwait(false);
        }

        var c = await Dados.PrimeiroAsync(Dados.Ler<ContatoDoCrm>().Where(x => x.PacienteId == pacienteId), ct).ConfigureAwait(false);
        return c is null ? null : await DetalharAsync(c, ct).ConfigureAwait(false);
    }

    public Task<Resultado<Guid>> CriarContatoAsync(DadosDoContato dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoCrm.Operar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            if (dados.PacienteId is { } pid && await Dados.ExisteAsync(Dados.Ler<ContatoDoCrm>().Where(x => x.PacienteId == pid), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Este paciente já está no CRM: abra o contato dele.", "nome");
            }

            var etapas = await EtapasAsync(ct, paraAlterar: true).ConfigureAwait(false);
            var c = ContatoDoCrm.Criar(dados.Nome, dados.Telefone, dados.Email, dados.Origem, dados.Observacao, dados.Etiquetas, dados.PacienteId,
                etapas.First(e => e.Ativa), Autor, Agora);
            Dados.Adicionar(c);
            Dados.Adicionar(InteracaoDoCrm.Registrar(c.Id, TipoDeInteracao.Nota, $"Contato criado{(c.Origem is { } o ? $" · origem: {o}" : null)}.", Autor.Nome, Agora));
            Auditar("crm.contato-criado", nameof(ContatoDoCrm), c.Id, "Contato criado no CRM");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return c.Id;
        }, ct);

    public Task<Resultado> AlterarContatoAsync(Guid contatoId, DadosDoContato dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoCrm.Operar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var c = await ContatoParaAlterarAsync(contatoId, ct).ConfigureAwait(false);
            c.Alterar(dados.Nome, dados.Telefone, dados.Email, dados.Origem, dados.Observacao, dados.Etiquetas, Autor, Agora);
            Auditar("crm.contato-alterado", nameof(ContatoDoCrm), c.Id, "Contato do CRM alterado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> MoverAsync(Guid contatoId, Guid etapaId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoCrm.Operar, async () =>
        {
            var c = await ContatoParaAlterarAsync(contatoId, ct).ConfigureAwait(false);
            var etapa = await ObterAsync(Dados.Ler<EtapaDoFunil>().Where(e => e.Id == etapaId), "Etapa não encontrada: recarregue a tela.", "etapa", ct).ConfigureAwait(false);
            if (c.MoverPara(etapa, Agora))
            {
                Dados.Adicionar(InteracaoDoCrm.Registrar(c.Id, TipoDeInteracao.MudancaDeEtapa, $"Etapa: {etapa.Nome}.", Autor.Nome, Agora));
                Auditar("crm.etapa", nameof(ContatoDoCrm), c.Id, $"Etapa: {etapa.Nome}");
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> AssumirAsync(Guid contatoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoCrm.Operar, async () =>
        {
            var c = await ContatoParaAlterarAsync(contatoId, ct).ConfigureAwait(false);
            c.Assumir(Autor, Agora);
            Dados.Adicionar(InteracaoDoCrm.Registrar(c.Id, TipoDeInteracao.Nota, $"{Autor.Nome} passou a cuidar do contato.", Autor.Nome, Agora));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> RegistrarAsync(Guid contatoId, TipoDeInteracao tipo, string? texto, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoCrm.Operar, async () =>
        {
            if (tipo is not (TipoDeInteracao.Nota or TipoDeInteracao.Ligacao or TipoDeInteracao.Mensagem))
            {
                throw new RegraVioladaException("À mão, registre uma nota, uma ligação ou uma mensagem; o resto vem da agenda.", "tipo");
            }

            var c = await ContatoParaAlterarAsync(contatoId, ct).ConfigureAwait(false);
            var i = InteracaoDoCrm.Registrar(c.Id, tipo, texto, Autor.Nome, Agora);
            Dados.Adicionar(i);
            // Ligar ou mandar mensagem a quem está em "Novo" já é contato: a etapa anda pelo gatilho "Contatou".
            if (tipo is TipoDeInteracao.Ligacao or TipoDeInteracao.Mensagem)
            {
                await AndarAsync(c, GatilhoDaEtapa.Contatou, Agora, somenteDoComeco: true, ct).ConfigureAwait(false);
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return i.Id;
        }, ct);

    public Task<Resultado<EnvioDoCrm>> PedirConfirmacaoAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoCrm.Operar, async () =>
        {
            var a = await ObterAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), "Consulta não encontrada: recarregue a tela.", "agendamento", ct)
                .ConfigureAwait(false);
            if (a.Situacao != SituacaoDoAgendamento.Agendado)
            {
                throw new RegraVioladaException(a.Situacao == SituacaoDoAgendamento.Confirmado ? "Esta consulta já está confirmada." : "Só se pede confirmação de consulta marcada e ainda não feita.",
                    "agendamento");
            }

            if (a.Data < Hoje)
            {
                throw new RegraVioladaException("Esta consulta já passou.", "agendamento");
            }

            var c = await ContatoDoPacienteParaAlterarAsync(a.PacienteId, ct).ConfigureAwait(false);
            if (await Dados.ExisteAsync(Dados.Ler<InteracaoDoCrm>().Where(i => i.AgendamentoId == a.Id && i.Tipo == TipoDeInteracao.PedidoDeConfirmacao), ct).ConfigureAwait(false)
                && !await Dados.ExisteAsync(Dados.Ler<InteracaoDoCrm>().Where(i => i.AgendamentoId == a.Id && i.Tipo == TipoDeInteracao.RespostaDaConfirmacao), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("A confirmação desta consulta já foi pedida e ainda não teve resposta: registre a resposta ou ligue.", "agendamento");
            }

            // Regras da Meta e LGPD (dono, 21/11): só quem consentiu e tem celular recebe; a mesma regra da confirmação automática.
            var pessoa = await ObterAsync(Dados.Ler<Contraparte>().Where(p => p.Id == a.PacienteId), "Paciente não encontrado.", null, ct).ConfigureAwait(false);
            var sem = RegraDaConfirmacaoPorWhatsApp.QuemRecebe(a.Situacao, pessoa.Consentimento.WhatsApp, pessoa.Telefone);
            if (sem != MotivoSemWhatsApp.Nenhum)
            {
                throw new RegraVioladaException($"{RegraDaConfirmacaoPorWhatsApp.Rotulo(sem)}: o pedido pelo WhatsApp não sai. Ligue para o paciente.", "agendamento");
            }

            var celular = new string(pessoa.Telefone!.Where(char.IsAsciiDigit).ToArray());

            var prof = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == a.ProfissionalId), ct).ConfigureAwait(false);
            var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
            var quando = $"{a.Data.ToString("dd/MM/yyyy", Br)} às {a.Inicio.ToString("HH:mm", Br)}";
            var pedido = InteracaoDoCrm.Registrar(c.Id, TipoDeInteracao.PedidoDeConfirmacao, $"Confirmação pedida da consulta de {quando}.", Autor.Nome, Agora, a.Id);
            Dados.Adicionar(pedido);
            var variaveis = new Dictionary<string, string>
            {
                ["primeiro_nome"] = c.Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0],
                ["clinica"] = config.NomeDaClinica ?? config.RazaoSocial ?? "Clínica",
                ["profissional"] = prof?.Nome ?? "Profissional",
                ["data"] = a.Data.ToString("dd/MM/yyyy", Br),
                ["hora"] = a.Inicio.ToString("HH:mm", Br),
            };
            var para = celular.StartsWith("55", StringComparison.Ordinal) && celular.Length >= 12 ? celular : "55" + celular;
            var r = await envio.EnviarAsync(new MensagemDoCrm(c.Id, c.PacienteId, a.Id, para, ModeloDoCrm.ConfirmacaoDeConsulta, variaveis, $"crm:{pedido.Id}"), ct)
                .ConfigureAwait(false);
            pedido.MarcarEnvio(FraseDoEnvio(r));
            Auditar("crm.confirmacao-pedida", nameof(Agendamento), a.Id, $"Confirmação pedida ({FraseDoEnvio(r)})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return r;
        }, ct);

    public Task<Resultado> RegistrarRespostaDaConfirmacaoAsync(Guid agendamentoId, RespostaDaConfirmacao resposta, string origem, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoCrm.Operar, () => ResponderAsync(agendamentoId, resposta, origem, Autor, ct), ct);

    /// <summary>
    /// O webhook do WhatsApp (Financeiro CDML) chama por aqui, sem pessoa logada: a resposta é do paciente, a origem confere o
    /// remetente (assinatura da Meta, lado do Financeiro). Recusa de regra (consulta que não existe mais) só não grava.
    /// </summary>
    async Task IRegistroDaRespostaDoCrm.RegistrarRespostaDaConfirmacaoAsync(Guid agendamentoId, RespostaDaConfirmacao resposta, string origem, CancellationToken ct)
    {
        try
        {
            await ResponderAsync(agendamentoId, resposta, origem, new Autor(null, "WhatsApp"), ct).ConfigureAwait(false);
        }
        catch (RegraVioladaException ex) when (ex.Campo == "agendamento")
        {
            // A consulta sumiu ou não se confirma mais: a resposta fica só no WhatsApp (o webhook não tem a quem avisar).
            Dados.Descartar();
        }
    }

    private async Task ResponderAsync(Guid agendamentoId, RespostaDaConfirmacao resposta, string? origem, Autor autor, CancellationToken ct)
    {
        if (!Enum.IsDefined(resposta)) throw new RegraVioladaException("Escolha a resposta do paciente.", "resposta");
        // A sincronização com a agenda salva por conta própria (e o salvar solta o que estava carregado): primeiro o contato, depois
        // o agendamento que vai ser confirmado, para a confirmação chegar de fato à agenda.
        var pacienteId = (await ObterAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), "Consulta não encontrada: recarregue a tela.", "agendamento", ct)
            .ConfigureAwait(false)).PacienteId;
        var c = await ContatoDoPacienteParaAlterarAsync(pacienteId, ct).ConfigureAwait(false);
        var a = await ObterAsync(Dados.Consultar<Agendamento>().Where(x => x.Id == agendamentoId), "Consulta não encontrada: recarregue a tela.", "agendamento", ct)
            .ConfigureAwait(false);
        var por = string.Equals(origem, "whatsapp", StringComparison.OrdinalIgnoreCase) ? "pelo WhatsApp" : "à recepção";
        var quando = $"{a.Data.ToString("dd/MM/yyyy", Br)} às {a.Inicio.ToString("HH:mm", Br)}";
        var texto = resposta switch
        {
            RespostaDaConfirmacao.Confirmou => $"Confirmou {por} a consulta de {quando}.",
            RespostaDaConfirmacao.QuerRemarcar => $"Quer remarcar a consulta de {quando} ({por}): ligar e oferecer outro horário.",
            RespostaDaConfirmacao.QuerCancelar => $"Quer cancelar a consulta de {quando} ({por}): ligar e cancelar na agenda.",
            _ => $"Não respondeu à confirmação da consulta de {quando}: ligar.",
        };
        Dados.Adicionar(InteracaoDoCrm.Registrar(c.Id, TipoDeInteracao.RespostaDaConfirmacao, texto, autor.Nome, Agora, a.Id));
        if (resposta == RespostaDaConfirmacao.Confirmou)
        {
            if (a.Situacao == SituacaoDoAgendamento.Agendado)
            {
                // Na agenda: o horário passa a "Confirmado", com quem confirmou. A sincronização não duplica (a resposta já está na linha).
                a.Confirmar(autor, Agora);
                Dados.Adicionar(InteracaoDoCrm.Registrar(c.Id, TipoDeInteracao.Confirmou, $"Consulta de {quando} confirmada na agenda.", autor.Nome, Agora, a.Id,
                    $"ag:{a.Id}:confirmou"));
            }
        }
        else if (resposta is RespostaDaConfirmacao.QuerRemarcar or RespostaDaConfirmacao.QuerCancelar or RespostaDaConfirmacao.NaoRespondeu)
        {
            await AndarAsync(c, GatilhoDaEtapa.Contatou, Agora, somenteDoComeco: false, ct, autor.Nome).ConfigureAwait(false);
        }

        Auditar("crm.confirmacao-respondida", nameof(Agendamento), a.Id, $"Resposta da confirmação: {resposta}");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
    }

    public Task<Resultado<int>> SincronizarAsync(IReadOnlyCollection<Guid>? pacientes = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoCrm.Operar, () => SincronizarInternoAsync(pacientes, ct), ct);

    public Task<Resultado<Guid>> CriarEtapaAsync(string? nome, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoCrm.Operar, async () =>
        {
            var etapas = await EtapasAsync(ct, paraAlterar: true).ConfigureAwait(false);
            if (etapas.Any(e => string.Equals(e.Nome, nome?.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new RegraVioladaException("Já há uma etapa com este nome.", "nome");
            }

            // A etapa nova entra antes de "Perdido" (o fim do funil fica no fim).
            var perdido = etapas.FirstOrDefault(e => e.Gatilho == GatilhoDaEtapa.Perdeu);
            var ordem = perdido?.Ordem ?? (etapas.Count == 0 ? 1 : etapas.Max(e => e.Ordem) + 1);
            perdido?.MudarOrdem(ordem + 1);
            var e = EtapaDoFunil.Criar(nome, ordem);
            Dados.Adicionar(e);
            Auditar("crm.etapa-criada", nameof(EtapaDoFunil), e.Id, $"Etapa do funil: {e.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return e.Id;
        }, ct);

    public Task<Resultado> RenomearEtapaAsync(Guid etapaId, string? nome, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoCrm.Operar, async () =>
        {
            var e = await ObterAsync(Dados.Consultar<EtapaDoFunil>().Where(x => x.Id == etapaId), "Etapa não encontrada: recarregue a tela.", "etapa", ct).ConfigureAwait(false);
            var antes = e.Nome;
            e.Renomear(nome);
            Auditar("crm.etapa-renomeada", nameof(EtapaDoFunil), e.Id, $"Etapa: de {antes} para {e.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> AtivarEtapaAsync(Guid etapaId, bool ativa, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoCrm.Operar, async () =>
        {
            var e = await ObterAsync(Dados.Consultar<EtapaDoFunil>().Where(x => x.Id == etapaId), "Etapa não encontrada: recarregue a tela.", "etapa", ct).ConfigureAwait(false);
            if (!ativa && await Dados.ContarAsync(Dados.Ler<EtapaDoFunil>().Where(x => x.Ativa && x.Id != etapaId), ct).ConfigureAwait(false) == 0)
            {
                throw new RegraVioladaException("O funil precisa de ao menos uma etapa ligada.", "etapa");
            }

            e.Ativar(ativa);
            Auditar(ativa ? "crm.etapa-ligada" : "crm.etapa-desligada", nameof(EtapaDoFunil), e.Id, e.Nome);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    // ---- Agenda → CRM ----

    /// <summary>
    /// Traz os fatos da agenda dos pacientes (todos com consulta desde <see cref="DiasDaAgendaNaLista"/> dias, ou os pedidos) para a
    /// linha do tempo, uma vez só, e anda a etapa pelo fato mais novo: marcou → Agendado, chegou → Compareceu, faltou → Retorno.
    /// Devolve quantos fatos novos entraram.
    /// </summary>
    private async Task<int> SincronizarInternoAsync(IReadOnlyCollection<Guid>? pacientes, CancellationToken ct, bool criarSemAgenda = false)
    {
        var etapas = await EtapasAsync(ct, paraAlterar: true).ConfigureAwait(false);
        var desde = Hoje.AddDays(-DiasDaAgendaNaLista);
        var consulta = Dados.Ler<Agendamento>();
        consulta = pacientes is null ? consulta.Where(a => a.Data >= desde) : consulta.Where(a => pacientes.Contains(a.PacienteId));
        var agendamentos = await Dados.ListarAsync(consulta, ct).ConfigureAwait(false);
        var ids = agendamentos.Select(a => a.PacienteId).Concat(criarSemAgenda && pacientes is not null ? pacientes : []).Distinct().ToList();
        if (ids.Count == 0)
        {
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return 0;
        }

        var contatos = (await Dados.ListarAsync(Dados.Consultar<ContatoDoCrm>().Where(c => c.PacienteId != null && ids.Contains(c.PacienteId!.Value)), ct).ConfigureAwait(false))
            .ToDictionary(c => c.PacienteId!.Value);
        var faltam = ids.Where(id => !contatos.ContainsKey(id)).ToList();
        if (faltam.Count > 0)
        {
            var pessoas = await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(p => faltam.Contains(p.Id)), ct).ConfigureAwait(false);
            var novo = etapas.FirstOrDefault(e => e.Ativa && e.Gatilho == GatilhoDaEtapa.Nenhum) ?? etapas.First(e => e.Ativa);
            foreach (var p in pessoas)
            {
                var c = ContatoDoCrm.Criar(p.Nome, ValidoOuNulo(p.Telefone), ValidoOuNulo(p.Email, email: true), "Agenda", null, null, p.Id, novo,
                    new Autor(null, "Sistema"), MenorData(agendamentos.Where(a => a.PacienteId == p.Id).Select(a => a.CriadoEm), Agora).AddSeconds(-1));
                Dados.Adicionar(c);
                contatos[p.Id] = c;
            }
        }

        var idsDosContatos = contatos.Values.Select(c => c.Id).ToList();
        var chaves = (await Dados.ListarAsync(Dados.Ler<InteracaoDoCrm>().Where(i => i.Chave != null && idsDosContatos.Contains(i.ContatoId)).Select(i => i.Chave!), ct)
            .ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        var profs = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>(), ct).ConfigureAwait(false)).ToDictionary(p => p.Id, p => p.Nome);
        var novos = 0;
        foreach (var grupo in agendamentos.GroupBy(a => a.PacienteId))
        {
            if (!contatos.TryGetValue(grupo.Key, out var c)) continue;
            var fatos = new List<(DateTimeOffset Em, TipoDeInteracao Tipo, GatilhoDaEtapa Gatilho, Agendamento A, string Chave)>();
            foreach (var a in grupo)
            {
                fatos.Add((a.CriadoEm, TipoDeInteracao.ConsultaMarcada, GatilhoDaEtapa.Agendou, a, $"ag:{a.Id}:marcada"));
                if (a.ConfirmadoEm is { } conf) fatos.Add((conf, TipoDeInteracao.Confirmou, GatilhoDaEtapa.Agendou, a, $"ag:{a.Id}:confirmou"));
                if (a.ChegouEm is { } chegou) fatos.Add((chegou, TipoDeInteracao.Compareceu, GatilhoDaEtapa.Compareceu, a, $"ag:{a.Id}:compareceu"));
                if (a.FaltaEm is { } falta) fatos.Add((falta, TipoDeInteracao.Falta, GatilhoDaEtapa.Faltou, a, $"ag:{a.Id}:falta"));
                if (a.CanceladoEm is { } cancelou) fatos.Add((cancelou, TipoDeInteracao.ConsultaCancelada, GatilhoDaEtapa.Nenhum, a, $"ag:{a.Id}:cancelada"));
            }

            // Em ordem de tempo; no mesmo instante, a consulta mais adiante na agenda é a mais nova, e dentro dela a ordem da vida da
            // consulta (marcou, confirmou, chegou, faltou/cancelou).
            foreach (var f in fatos.Where(f => !chaves.Contains(f.Chave)).OrderBy(f => f.Em).ThenBy(f => f.A.Data).ThenBy(f => f.A.Inicio).ThenBy(f => Ordem(f.Tipo)))
            {
                var quando = $"{f.A.Data.ToString("dd/MM/yyyy", Br)} às {f.A.Inicio.ToString("HH:mm", Br)}";
                var prof = profs.GetValueOrDefault(f.A.ProfissionalId, "profissional");
                var texto = f.Tipo switch
                {
                    TipoDeInteracao.ConsultaMarcada => $"Consulta marcada para {quando} com {prof}.",
                    TipoDeInteracao.Confirmou => $"Consulta de {quando} confirmada.",
                    TipoDeInteracao.Compareceu => $"Compareceu à consulta de {quando} com {prof}.",
                    TipoDeInteracao.Falta => $"Faltou à consulta de {quando} com {prof}.",
                    _ => $"Consulta de {quando} cancelada.",
                };
                Dados.Adicionar(InteracaoDoCrm.Registrar(c.Id, f.Tipo, texto, "Agenda", f.Em, f.A.Id, f.Chave));
                chaves.Add(f.Chave);
                novos++;
                if (f.Tipo == TipoDeInteracao.Falta)
                {
                    // Faltou aciona o retorno: a tarefa de ligar fica na linha do tempo, e a etapa vai para a do gatilho "Faltou".
                    Dados.Adicionar(InteracaoDoCrm.Registrar(c.Id, TipoDeInteracao.Retorno, "Retorno: ligar para remarcar a consulta perdida.", "Agenda", f.Em, f.A.Id,
                        $"ag:{f.A.Id}:retorno"));
                }

                // Só o fato mais novo que a etapa atual move o funil (mexer à mão depois vence o que veio antes).
                if (f.Gatilho != GatilhoDaEtapa.Nenhum && f.Em >= c.EtapaDesde && etapas.FirstOrDefault(e => e.Ativa && e.Gatilho == f.Gatilho) is { } alvo
                    && c.MoverPara(alvo, f.Em))
                {
                    Dados.Adicionar(InteracaoDoCrm.Registrar(c.Id, TipoDeInteracao.MudancaDeEtapa, $"Etapa: {alvo.Nome} (pela agenda).", "Agenda", f.Em, f.A.Id));
                }
            }
        }

        novos += await SincronizarWhatsAppAsync(contatos, chaves, etapas, ct).ConfigureAwait(false);
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return novos;
    }

    /// <summary>
    /// A MESMA confirmação da agenda (módulo do WhatsApp da recepção, uma verdade só): a mensagem que saiu e a resposta do paciente
    /// entram na linha do tempo, uma vez cada ("wa:{id}"). Pediu para remarcar ou cancelar anda a etapa para a do contato. O convite
    /// de retenção também; e quem foi convidado e marcou depois "sai da retenção", o que fica na linha do tempo.
    /// </summary>
    private async Task<int> SincronizarWhatsAppAsync(Dictionary<Guid, ContatoDoCrm> contatos, HashSet<string> chaves, IReadOnlyList<EtapaDoFunil> etapas, CancellationToken ct)
    {
        var pids = contatos.Keys.ToList();
        var enviadas = await Dados.ListarAsync(Dados.Ler<MensagemDeWhatsApp>().Where(m => m.PacienteId != null && pids.Contains(m.PacienteId!.Value) && m.EnviadaEm != null
            && m.Finalidade != FinalidadeDaMensagem.Teste), ct).ConfigureAwait(false);
        var recebidas = await Dados.ListarAsync(Dados.Ler<MensagemRecebidaDoWhatsApp>().Where(r => r.PacienteId != null && pids.Contains(r.PacienteId!.Value)
            && r.Interpretacao != RespostaDoPaciente.Nenhuma), ct).ConfigureAwait(false);
        var novos = 0;
        foreach (var m in enviadas)
        {
            var c = contatos[m.PacienteId!.Value];
            var chave = $"wa:{m.Id}:enviada";
            if (!chaves.Add(chave)) continue;
            var horario = m.DataDoHorario is { } d && m.HoraDoHorario is { } h ? $" da consulta de {d.ToString("dd/MM/yyyy", Br)} às {h.ToString("HH:mm", Br)}" : null;
            var texto = m.Finalidade switch
            {
                FinalidadeDaMensagem.ConfirmacaoDeHorario => $"WhatsApp: pedido de confirmação{horario} enviado.",
                FinalidadeDaMensagem.OfertaDeVaga => $"WhatsApp: oferta de horário{horario} enviada.",
                _ => "WhatsApp: convite de retenção enviado.",
            };
            Dados.Adicionar(InteracaoDoCrm.Registrar(c.Id, m.Finalidade == FinalidadeDaMensagem.ConfirmacaoDeHorario ? TipoDeInteracao.PedidoDeConfirmacao : TipoDeInteracao.Mensagem,
                texto, "WhatsApp", m.EnviadaEm!.Value, m.AgendamentoId, chave));
            novos++;
        }

        foreach (var r in recebidas.OrderBy(x => x.RecebidaEm))
        {
            var c = contatos[r.PacienteId!.Value];
            var chave = $"wa:{r.Id}:recebida";
            if (!chaves.Add(chave)) continue;
            var texto = r.Interpretacao switch
            {
                RespostaDoPaciente.Confirmou => "Confirmou pelo WhatsApp.",
                RespostaDoPaciente.PediuRemarcar => "Pediu pelo WhatsApp para remarcar: remarque na agenda.",
                RespostaDoPaciente.PediuCancelar => "Pediu pelo WhatsApp para cancelar: cancele na agenda.",
                RespostaDoPaciente.QuerAgendar => "Respondeu ao convite de retenção: quer agendar.",
                RespostaDoPaciente.AceitouVaga => "Aceitou pelo WhatsApp o horário oferecido.",
                RespostaDoPaciente.RecusouVaga => "Recusou pelo WhatsApp o horário oferecido.",
                _ => "Respondeu pelo WhatsApp.",
            };
            Dados.Adicionar(InteracaoDoCrm.Registrar(c.Id, TipoDeInteracao.RespostaDaConfirmacao, texto, "WhatsApp", r.RecebidaEm, r.AgendamentoId, chave));
            novos++;
            if (r.Interpretacao is RespostaDoPaciente.PediuRemarcar or RespostaDoPaciente.PediuCancelar or RespostaDoPaciente.QuerAgendar
                && r.RecebidaEm >= c.EtapaDesde && etapas.FirstOrDefault(e => e.Ativa && e.Gatilho == GatilhoDaEtapa.Contatou) is { } contatado && c.MoverPara(contatado, r.RecebidaEm))
            {
                Dados.Adicionar(InteracaoDoCrm.Registrar(c.Id, TipoDeInteracao.MudancaDeEtapa, $"Etapa: {contatado.Nome} (pelo WhatsApp).", "WhatsApp", r.RecebidaEm));
            }
        }

        // Retenção: convidado que marcou consulta depois do convite sai da retenção sozinho (o motor da retenção já tira da lista quem tem
        // horário marcado); aqui só fica escrito na linha do tempo, uma vez por convite.
        foreach (var convite in enviadas.Where(m => m.Finalidade == FinalidadeDaMensagem.ConviteDeRetencao))
        {
            var pid = convite.PacienteId!.Value;
            var chave = $"ret:{convite.Id}:voltou";
            if (chaves.Contains(chave)) continue;
            var marcou = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(a => a.PacienteId == pid && a.CriadoEm > convite.EnviadaEm!.Value)
                .OrderBy(a => a.CriadoEm), ct).ConfigureAwait(false);
            if (marcou is null) continue;
            chaves.Add(chave);
            Dados.Adicionar(InteracaoDoCrm.Registrar(contatos[pid].Id, TipoDeInteracao.Nota,
                $"Saiu da retenção: marcou consulta para {marcou.Data.ToString("dd/MM/yyyy", Br)} depois do convite.", "Agenda", marcou.CriadoEm, marcou.Id, chave));
            novos++;
        }

        return novos;
    }

    private async Task AndarAsync(ContatoDoCrm c, GatilhoDaEtapa gatilho, DateTimeOffset em, bool somenteDoComeco, CancellationToken ct, string? autor = null)
    {
        var etapas = await EtapasAsync(ct).ConfigureAwait(false);
        var atual = etapas.FirstOrDefault(e => e.Id == c.EtapaId);
        if (somenteDoComeco && atual is not null && atual.Gatilho != GatilhoDaEtapa.Nenhum) return;
        if (etapas.FirstOrDefault(e => e.Ativa && e.Gatilho == gatilho) is { } alvo && c.MoverPara(alvo, em))
        {
            Dados.Adicionar(InteracaoDoCrm.Registrar(c.Id, TipoDeInteracao.MudancaDeEtapa, $"Etapa: {alvo.Nome}.", autor ?? Autor.Nome, em));
        }
    }

    // ---- Leitura ----

    /// <summary>As etapas em ordem; na primeira vez, o funil padrão é criado (dado da clínica, configurável depois).</summary>
    private async Task<List<EtapaDoFunil>> EtapasAsync(CancellationToken ct, bool paraAlterar = false)
    {
        var etapas = await Dados.ListarAsync((paraAlterar ? Dados.Consultar<EtapaDoFunil>() : Dados.Ler<EtapaDoFunil>()).OrderBy(e => e.Ordem), ct).ConfigureAwait(false);
        if (etapas.Count > 0) return etapas;
        var padrao = FunilPadrao.Etapas.Select((e, i) => EtapaDoFunil.Criar(e.Nome, i + 1, e.Gatilho)).ToList();
        foreach (var e in padrao) Dados.Adicionar(e);
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return padrao;
    }

    private async Task<List<ContatoNaLista>> NaListaAsync(IReadOnlyList<ContatoDoCrm> contatos, IReadOnlyList<EtapaDoFunil> etapas, CancellationToken ct)
    {
        var ativas = etapas.Where(e => e.Ativa).OrderBy(e => e.Ordem).ToList();
        var ids = contatos.Select(c => c.Id).ToList();
        var ultimos = (await Dados.ListarAsync(Dados.Ler<InteracaoDoCrm>().Where(i => ids.Contains(i.ContatoId) && i.Tipo != TipoDeInteracao.MudancaDeEtapa), ct)
            .ConfigureAwait(false)).GroupBy(i => i.ContatoId).ToDictionary(g => g.Key, g => g.OrderByDescending(i => i.Em).First());
        var pids = contatos.Where(c => c.PacienteId is not null).Select(c => c.PacienteId!.Value).ToList();
        var proximas = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => pids.Contains(a.PacienteId) && a.Data >= Hoje
                && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)), ct).ConfigureAwait(false))
            .GroupBy(a => a.PacienteId).ToDictionary(g => g.Key, g => g.Min(a => a.Data.ToDateTime(a.Inicio)));
        return contatos.Select(c =>
        {
            var etapa = etapas.FirstOrDefault(e => e.Id == c.EtapaId);
            var pos = ativas.FindIndex(e => e.Id == c.EtapaId) + 1;
            var u = ultimos.GetValueOrDefault(c.Id);
            return new ContatoNaLista(c.Id, c.Nome, c.PacienteId, c.Telefone, c.Origem, c.ResponsavelNome, c.Etiquetas, c.EtapaId, etapa?.Nome ?? "—", pos, ativas.Count,
                c.EtapaDesde, c.PacienteId is { } p && proximas.TryGetValue(p, out var prox) ? prox : null, u?.Em, u?.Texto);
        }).ToList();
    }

    private async Task<ContatoDetalhado> DetalharAsync(ContatoDoCrm c, CancellationToken ct)
    {
        var etapas = await EtapasAsync(ct).ConfigureAwait(false);
        var item = (await NaListaAsync([c], etapas, ct).ConfigureAwait(false))[0];
        // Relacionamento, não funil (dono, 21/11/2026): a mudança de etapa não aparece na linha do tempo.
        var linha = await Dados.ListarAsync(Dados.Ler<InteracaoDoCrm>().Where(i => i.ContatoId == c.Id && i.Tipo != TipoDeInteracao.MudancaDeEtapa)
            .OrderByDescending(i => i.Em), ct).ConfigureAwait(false);
        var consultas = new List<ConsultaDoContato>();
        if (c.PacienteId is { } pid)
        {
            var ags = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.PacienteId == pid && a.Data >= Hoje.AddDays(-DiasDaAgendaNaLista))
                .OrderByDescending(a => a.Data).ThenByDescending(a => a.Inicio), ct).ConfigureAwait(false);
            var profs = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>(), ct).ConfigureAwait(false)).ToDictionary(p => p.Id, p => p.Nome);
            var pedidas = linha.Where(i => i.Tipo == TipoDeInteracao.PedidoDeConfirmacao && i.AgendamentoId is not null).Select(i => i.AgendamentoId!.Value).ToHashSet();
            var respondidas = linha.Where(i => i.Tipo == TipoDeInteracao.RespostaDaConfirmacao && i.AgendamentoId is not null).Select(i => i.AgendamentoId!.Value).ToHashSet();
            var pessoa = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(p => p.Id == pid), ct).ConfigureAwait(false);
            consultas.AddRange(ags.Take(10).Select(a =>
            {
                var sem = RegraDaConfirmacaoPorWhatsApp.QuemRecebe(SituacaoDoAgendamento.Agendado, pessoa?.Consentimento.WhatsApp ?? false, pessoa?.Telefone);
                return new ConsultaDoContato(a.Id, a.Data, a.Inicio, profs.GetValueOrDefault(a.ProfissionalId, "Profissional"), a.Situacao,
                    pedidas.Contains(a.Id) && !respondidas.Contains(a.Id),
                    a.Situacao == SituacaoDoAgendamento.Agendado && a.Data >= Hoje && (!pedidas.Contains(a.Id) || respondidas.Contains(a.Id)),
                    sem == MotivoSemWhatsApp.Nenhum ? null : RegraDaConfirmacaoPorWhatsApp.Rotulo(sem));
            }));
        }

        return new ContatoDetalhado(item, c.Email, c.Observacao,
            linha.Select(i => new InteracaoNaTela(i.Id, i.Tipo, FunilPadrao.Rotulo(i.Tipo), i.Texto, i.Em, i.AutorNome, i.AgendamentoId, i.Envio)).ToList(), consultas,
            etapas.Select(e => new EtapaNaTela(e.Id, e.Nome, e.Ordem, e.Gatilho, e.Ativa, 0)).ToList());
    }

    private async Task<ContatoDoCrm> ContatoParaAlterarAsync(Guid id, CancellationToken ct) =>
        await ObterAsync(Dados.Consultar<ContatoDoCrm>().Where(c => c.Id == id), "Contato não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);

    private async Task<ContatoDoCrm> ContatoDoPacienteParaAlterarAsync(Guid pacienteId, CancellationToken ct)
    {
        await SincronizarInternoAsync([pacienteId], ct, criarSemAgenda: true).ConfigureAwait(false);
        return await ObterAsync(Dados.Consultar<ContatoDoCrm>().Where(c => c.PacienteId == pacienteId), "Paciente não encontrado no CRM.", null, ct).ConfigureAwait(false);
    }

    private static int Ordem(TipoDeInteracao t) => t switch
    {
        TipoDeInteracao.ConsultaMarcada => 1,
        TipoDeInteracao.Confirmou => 2,
        TipoDeInteracao.Compareceu => 3,
        _ => 4,
    };

    private static string FraseDoEnvio(EnvioDoCrm r) => r.Simulado ? "Simulado: nada saiu (sem chave do WhatsApp)."
        : r.Desfecho switch
        {
            DesfechoExterno.Sucesso => "Aceito pelo WhatsApp (aceitar não é entregar).",
            DesfechoExterno.Recusado => $"Recusado: {r.Motivo ?? "sem motivo"}. Ligue para o paciente.",
            DesfechoExterno.NaoSeSabe => "Não deu para confirmar o envio: pode ter saído. Não peça de novo; espere ou ligue.",
            _ => "WhatsApp não configurado: nada saiu.",
        };

    private static string? ValidoOuNulo(string? valor, bool email = false)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        if (email) return valor.Contains('@', StringComparison.Ordinal) && valor.Length <= ContatoDoCrm.EmailMaximo ? valor.Trim() : null;
        var d = new string(valor.Where(char.IsAsciiDigit).ToArray());
        return d.Length is >= 10 and <= 13 ? d : null;
    }

    private static DateTimeOffset MenorData(IEnumerable<DateTimeOffset> datas, DateTimeOffset padrao)
    {
        var lista = datas.ToList();
        return lista.Count == 0 ? padrao : lista.Min();
    }
}
