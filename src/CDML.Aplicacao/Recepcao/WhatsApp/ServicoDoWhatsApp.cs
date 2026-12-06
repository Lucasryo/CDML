using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Integracoes;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.WhatsApp;

/// <summary>
/// O WhatsApp oficial do lado de quem está logado: a configuração e o teste (administração, como o e-mail), as respostas dos
/// pacientes e as confirmações do dia (recepção), o selo do agendamento e a oferta de vaga da lista de espera. Toda escrita
/// grava a trilha no mesmo salvamento.
/// </summary>
public sealed class ServicoDoWhatsApp(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario, IEnvioDeWhatsApp envio)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDoWhatsApp
{
    /// <summary>O endereço que a clínica cadastra no painel da Meta (Callback URL), depois do domínio da instalação.</summary>
    public const string EnderecoDoWebhook = "/integracoes/whatsapp/webhook";

    private const string EntidadeDoTeste = "WhatsApp";

    public async Task<EstadoDoWhatsApp> EstadoAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDasIntegracoes.Configurar);
        var config = await ConfiguracaoAsync(paraAlterar: false, ct).ConfigureAwait(false);
        var teste = await Dados.PrimeiroAsync(Dados.Ler<MensagemDeWhatsApp>().Where(m => m.Finalidade == FinalidadeDaMensagem.Teste)
            .OrderByDescending(m => m.CriadaEm), ct).ConfigureAwait(false);
        var modelos = ModelosDoWhatsApp.Todos
            .Select(m => new ModeloNaTela(m.Finalidade, m.Retencao is { } r ? envio.NomeDoModeloDeRetencao(r) : envio.NomeDoModelo(m.Finalidade), m.Idioma, m.Categoria, m.Corpo, m.Botoes, m.Rodape)).ToList();
        return new EstadoDoWhatsApp(envio.Modo, envio.Configurado, envio.NumeroExibido, envio.Pendencias, config.ConfirmacaoLigada, config.HoraDaConfirmacao,
            config.OfertaDeVagaLigada, config.AlteradaEm, string.IsNullOrEmpty(config.AlteradaPorNome) ? null : config.AlteradaPorNome, modelos,
            teste is null ? null : new UltimoTesteDoWhatsApp(teste.CriadaEm, teste.CriadaPorNome, teste.TelefoneMascarado, teste.Situacao, teste.Motivo),
            EnderecoDoWebhook, config.HorasDeAntecedencia);
    }

    public Task<Resultado> SalvarAsync(DadosDoWhatsApp dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasIntegracoes.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            if (dados.HoraDaConfirmacao is not { } hora)
            {
                throw new RegraVioladaException("Escolha a hora do envio.", "hora");
            }

            var config = await ConfiguracaoAsync(paraAlterar: true, ct).ConfigureAwait(false);
            config.Definir(dados.ConfirmacaoLigada, hora, dados.OfertaDeVagaLigada, Autor, Agora);
            config.DefinirAntecedencia(dados.HorasDeAntecedencia, Autor, Agora);
            Auditar("whatsapp.configuracao", nameof(ConfiguracaoDoWhatsApp), config.Id,
                $"Confirmação automática por WhatsApp {(dados.ConfirmacaoLigada ? "ligada" : "desligada")} " +
                (dados.HorasDeAntecedencia is { } h ? $"({h} horas antes da consulta); " : $"(envio às {hora:HH\\:mm} do dia útil anterior); ") +
                $"oferta de vaga por WhatsApp {(dados.OfertaDeVagaLigada ? "ligada" : "desligada")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<TesteDoWhatsApp>> EnviarTesteAsync(string? numero, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasIntegracoes.Configurar, async () =>
        {
            var para = TelefoneCelular.Normalizar(numero)
                ?? throw new RegraVioladaException("Digite um celular com DDD, como (11) 98765-4321. O teste vai para ele.", "numero");
            if (envio.Modo == ModoDoEnvioDeWhatsApp.Desligado || !envio.Configurado)
            {
                return new TesteDoWhatsApp(DesfechoExterno.NaoConfigurado, false,
                    "O WhatsApp não está ligado neste servidor, então nada foi tentado. " + string.Join(' ', envio.Pendencias));
            }

            var clinica = await ExecutorDaConfirmacaoPorWhatsApp.NomeDaClinicaAsync(Dados, ct).ConfigureAwait(false) ?? "clínica";
            var minuto = Agora.UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
            var resumo = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Usuario.Id}-{para}")))[..12].ToLowerInvariant();
            var chave = $"teste-{resumo}-{minuto}";
            if (await Dados.ExisteAsync(Dados.Ler<MensagemDeWhatsApp>().Where(m => m.ChaveDeIdempotencia == chave), ct).ConfigureAwait(false))
            {
                return new TesteDoWhatsApp(DesfechoExterno.Sucesso, false, "Um teste para este número acabou de ser pedido. Espere um minuto antes de pedir outro.");
            }

            var amanha = Calendario.ProximoDiaUtil(Hoje.AddDays(1));
            var horario = new HorarioNaMensagem("Teste", clinica, "o profissional de teste", amanha, new TimeOnly(10, 0));
            var mensagem = MensagemDeWhatsApp.Preparar(FinalidadeDaMensagem.Teste, chave, envio.NomeDoModelo(FinalidadeDaMensagem.ConfirmacaoDeHorario), para,
                null, null, null, null, null, null, Autor, Agora);
            var feita = await new EntregaDoWhatsApp(Dados, envio, Relogio).EnviarAsync(mensagem, new PedidoDeWhatsApp(para, horario, chave), Autor, "whatsapp.teste",
                EntidadeDoTeste, null, "Mensagem de teste do WhatsApp", ct).ConfigureAwait(false);
            if (feita is null)
            {
                return new TesteDoWhatsApp(DesfechoExterno.Sucesso, false, "Um teste para este número acabou de ser pedido. Espere um minuto antes de pedir outro.");
            }

            return feita.Situacao switch
            {
                SituacaoDaMensagem.GravadaEmArquivo => new TesteDoWhatsApp(DesfechoExterno.Sucesso, true,
                    "Gravada em arquivo na pasta de homologação. Nada foi enviado: abra o arquivo para ver o pedido que iria à Meta."),
                SituacaoDaMensagem.Falhou => new TesteDoWhatsApp(DesfechoExterno.Recusado, false, $"{feita.Motivo} Confira o modelo, o número e o token no painel da Meta."),
                SituacaoDaMensagem.SemConfirmacao or SituacaoDaMensagem.Preparada => new TesteDoWhatsApp(DesfechoExterno.NaoSeSabe, false,
                    $"Não deu para confirmar o envio ({feita.Motivo?.TrimEnd('.')}). Ela pode ter saído: confira o celular antes de testar de novo."),
                _ => new TesteDoWhatsApp(DesfechoExterno.Sucesso, false,
                    "A Meta aceitou a mensagem de teste. Confira o celular: quando chegar, o \"último teste\" passa a \"Entregue\" (é o webhook funcionando)."),
            };
        }, ct);

    public async Task<ListaFiltrada<MensagemDoPacienteNaTela>> MensagensDosPacientesAsync(FiltroDosPedidos filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var todas = await MensagensDosPacientesAsync(ct).ConfigureAwait(false);
        var offset = Agora.Offset;
        return ListaFiltrada.De(todas.ToList(), m => filtro.Aceita(m, em => DateOnly.FromDateTime(em.ToOffset(offset).DateTime)));
    }

    public async Task<IReadOnlyList<MensagemDoPacienteNaTela>> MensagensDosPacientesAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var desde = Agora.AddDays(-7);
        var linhas = await Dados.ListarAsync(Dados.Ler<MensagemRecebidaDoWhatsApp>()
            .Where(r => (r.PedeAcao && r.ResolvidaEm == null) || r.RecebidaEm >= desde)
            .OrderByDescending(r => r.RecebidaEm).Take(300), ct).ConfigureAwait(false);
        if (linhas.Count == 0)
        {
            return [];
        }

        var pacientes = linhas.Where(l => l.PacienteId != null).Select(l => l.PacienteId!.Value).Distinct().ToList();
        var nomes = (await Dados.ListarAsync(
            from c in Dados.Ler<Contraparte>().Where(c => pacientes.Contains(c.Id))
            join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            select new { c.Id, c.Nome, NomeSocial = f == null ? null : f.NomeSocial }, ct).ConfigureAwait(false))
            .ToDictionary(x => x.Id, x => Paciente.NomeParaChamar(x.Nome, x.NomeSocial));
        var agendamentos = linhas.Where(l => l.AgendamentoId != null).Select(l => l.AgendamentoId!.Value).Distinct().ToList();
        var horarios = (await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => agendamentos.Contains(a.Id))
            join p in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals p.Id
            select new { a.Id, a.Data, a.Inicio, a.Situacao, a.ProfissionalId, Profissional = p.Nome }, ct).ConfigureAwait(false))
            .ToDictionary(x => x.Id);
        var respondidas = linhas.Where(l => l.MensagemId != null).Select(l => l.MensagemId!.Value).Distinct().ToList();
        var levaram = respondidas.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<MensagemDeWhatsApp>().Where(m => respondidas.Contains(m.Id))
            .Select(m => new { m.Id, m.DataDoHorario, m.HoraDoHorario }), ct).ConfigureAwait(false)).ToDictionary(m => m.Id);
        var convites = respondidas.Count == 0 ? [] : (await Dados.ListarAsync(
            from c in Dados.Ler<ConviteDeRetencao>().Where(c => c.MensagemId != null && respondidas.Contains(c.MensagemId.Value))
            join g in Dados.Ler<RegraDeRetencao>() on c.RegraId equals g.Id
            select new { MensagemId = c.MensagemId!.Value, g.Nome }, ct).ConfigureAwait(false)).GroupBy(c => c.MensagemId).ToDictionary(g => g.Key, g => g.First().Nome);

        return linhas
            .OrderByDescending(l => l.Pendente).ThenByDescending(l => l.Pendente && l.EhPedidoDoHorario).ThenByDescending(l => l.RecebidaEm)
            .Select(l =>
            {
                var h = l.AgendamentoId is { } ag && horarios.TryGetValue(ag, out var x) ? x : null;
                var levou = l.MensagemId is { } mid && levaram.TryGetValue(mid, out var y) ? y : null;
                return new MensagemDoPacienteNaTela(l.Id, l.RecebidaEm, l.PacienteId,
                    l.PacienteId is { } p && nomes.TryGetValue(p, out var nome) ? nome : "Número não cadastrado",
                    TelefoneCelular.Mascarar(l.Telefone), l.AgendamentoId,
                    h is null ? null : $"{h.Data.ToString("ddd dd/MM", PtBr)} às {h.Inicio:HH\\:mm}", h?.Profissional, l.Tipo, l.Interpretacao,
                    l.Texto, l.Efeito, l.PedeAcao, l.ResolvidaEm, l.ResolvidaPorNome, l.Desfecho, l.EhPedidoDoHorario, h?.Data, h?.Situacao,
                    h is not null && levou is not null && (levou.DataDoHorario != h.Data || levou.HoraDoHorario != h.Inicio),
                    l.MensagemId is { } cm && convites.TryGetValue(cm, out var regra) ? regra : null, h?.ProfissionalId);
            })
            .ToList();
    }

    public Task<Resultado> ResolverAsync(Guid mensagemRecebidaId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var r = await ObterAsync(Dados.Consultar<MensagemRecebidaDoWhatsApp>().Where(x => x.Id == mensagemRecebidaId),
                "Mensagem não encontrada: recarregue a tela.", null, ct).ConfigureAwait(false);
            r.Resolver(Autor, Agora);
            Auditar("whatsapp.resolvida", r.AgendamentoId is null ? nameof(MensagemRecebidaDoWhatsApp) : nameof(Agendamento), r.AgendamentoId ?? r.Id,
                $"Mensagem do WhatsApp de {TelefoneCelular.Mascarar(r.Telefone)} resolvida pela recepção");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<PedidoResolvido>> ResolverPedidoAsync(Guid mensagemRecebidaId, DesfechoDoPedido desfecho, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var r = await ObterAsync(Dados.Consultar<MensagemRecebidaDoWhatsApp>().Where(x => x.Id == mensagemRecebidaId),
                "Pedido não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            if (!r.Pendente)
            {
                throw new RegraVioladaException(r.ResolvidaPorNome is { } por ? $"Já resolvido por {por}." : "Este pedido não está aberto.", "resolver");
            }

            if (!r.EhPedidoDoHorario)
            {
                throw new RegraVioladaException("Esta mensagem não é um pedido de remarcar ou cancelar: marque como lida.", "resolver");
            }

            var a = await ObterAsync(Dados.Consultar<Agendamento>().Where(x => x.Id == r.AgendamentoId), "O horário do pedido não foi encontrado: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            var quando = $"{a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}";
            VagaPedida? vaga = null;
            switch (desfecho)
            {
                case DesfechoDoPedido.HorarioCancelado when a.Aberto:
                    a.Cancelar(MotivoDoCancelamentoPeloPaciente, Autor, Agora);
                    Auditar("agenda.cancelado", nameof(Agendamento), a.Id, $"Horário de {quando} cancelado a pedido do paciente pelo WhatsApp", a.MotivoDoCancelamento);
                    vaga = new VagaPedida(a.ProfissionalId, a.Data, a.Inicio);
                    await TrocarSalaDaTeleconsultaAsync(a, ct).ConfigureAwait(false);
                    await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false);
                    break;
                case DesfechoDoPedido.HorarioCancelado when a.Situacao != SituacaoDoAgendamento.Cancelado:
                    throw new RegraVioladaException($"O horário está \"{Agendamento.Rotulo(a.Situacao).ToLower(PtBr)}\": não se cancela mais. Mantenha e fale com o paciente.", "resolver");
                case DesfechoDoPedido.HorarioRemarcado:
                    var levou = r.MensagemId is { } mid
                        ? await Dados.PrimeiroAsync(Dados.Ler<MensagemDeWhatsApp>().Where(m => m.Id == mid).Select(m => new { m.DataDoHorario, m.HoraDoHorario }), ct)
                            .ConfigureAwait(false)
                        : null;
                    if (levou is null || (levou.DataDoHorario == a.Data && levou.HoraDoHorario == a.Inicio))
                    {
                        throw new RegraVioladaException("Remarque na agenda: o pedido fecha sozinho quando o horário novo for gravado.", "resolver");
                    }

                    break;
                case DesfechoDoPedido.Mantido or DesfechoDoPedido.HorarioCancelado:
                    break;
                default:
                    throw new RegraVioladaException("Escolha: cancelar o horário, remarcar ou manter.", "resolver");
            }

            r.Fechar(desfecho, Autor, Agora);
            Auditar("whatsapp.pedido-fechado", nameof(Agendamento), a.Id,
                $"Pedido do paciente pelo WhatsApp ({(r.Interpretacao == RespostaDoPaciente.PediuCancelar ? "cancelar" : "remarcar")}) do horário de {quando} fechado: "
                + MensagemRecebidaDoWhatsApp.Rotulo(desfecho).ToLower(PtBr));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new PedidoResolvido(desfecho, vaga);
        }, ct);

    public async Task<IReadOnlyDictionary<Guid, PedidoAbertoDoHorario>> PedidosAbertosAsync(IReadOnlyCollection<Guid> agendamentos, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver) && !Usuario.Pode(PermissoesDaRecepcao.VerPropriaAgenda))
        {
            throw new UnauthorizedAccessException(FraseSemPermissao(PermissoesDaRecepcao.Ver));
        }

        ArgumentNullException.ThrowIfNull(agendamentos);
        return agendamentos.Count == 0 ? new Dictionary<Guid, PedidoAbertoDoHorario>() : await PedidosAsync(agendamentos.Distinct().ToList(), ct).ConfigureAwait(false);
    }

    /// <summary>O pedido aberto mais recente de cada horário (remarcar ou cancelar pelo WhatsApp).</summary>
    private async Task<Dictionary<Guid, PedidoAbertoDoHorario>> PedidosAsync(List<Guid> agendamentos, CancellationToken ct)
    {
        if (agendamentos.Count == 0)
        {
            return [];
        }

        var abertos = await Dados.ListarAsync(Dados.Ler<MensagemRecebidaDoWhatsApp>()
            .Where(r => r.AgendamentoId != null && agendamentos.Contains(r.AgendamentoId.Value) && r.PedeAcao && r.ResolvidaEm == null
                && (r.Interpretacao == RespostaDoPaciente.PediuRemarcar || r.Interpretacao == RespostaDoPaciente.PediuCancelar))
            .Select(r => new { r.Id, AgendamentoId = r.AgendamentoId!.Value, r.Interpretacao, r.RecebidaEm }), ct).ConfigureAwait(false);
        return abertos.GroupBy(r => r.AgendamentoId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.RecebidaEm).Select(r => new PedidoAbertoDoHorario(r.Id, r.Interpretacao)).First());
    }

    /// <summary>O motivo que o cancelamento pelo pedido leva (a tela mostra antes de confirmar).</summary>
    public const string MotivoDoCancelamentoPeloPaciente = "O paciente pediu pelo WhatsApp.";

    public Task<ConfirmacoesDoDia> ConfirmacoesAsync(DateOnly data, CancellationToken ct = default) => ConfirmacoesAsync(data, FiltroDasConfirmacoes.Nenhum, ct);

    public async Task<ConfirmacoesDoDia> ConfirmacoesAsync(DateOnly data, FiltroDasConfirmacoes filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var config = await ConfiguracaoAsync(paraAlterar: false, ct).ConfigureAwait(false);
        var linhas = await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => a.Data == data && !a.SemHorario)
            join c in Dados.Ler<Contraparte>() on a.PacienteId equals c.Id
            join f in Dados.Ler<Paciente>() on a.PacienteId equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            join p in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals p.Id
            select new { a.Id, a.PacienteId, a.Data, a.Inicio, a.Situacao, a.ConfirmadoPorNome, c.Nome, NomeSocial = f == null ? null : f.NomeSocial, c.Telefone,
                ConsenteWhatsApp = c.Consentimento.WhatsApp, Profissional = p.Nome, a.ProfissionalId,
                ConvenioId = a.ConvenioId ?? a.TabelaDoConvenioId, a.TipoDeAtendimentoId }, ct).ConfigureAwait(false); // v114 (Bloco 2e): a assistência sem ANS vai pela tabela
        var nomesDosConvenios = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        var ids = linhas.Select(l => l.Id).ToList();
        var mensagens = await UltimasConfirmacoesAsync(ids, ct).ConfigureAwait(false);
        var pedidos = await PedidosAsync(ids, ct).ConfigureAwait(false);
        var ligado = config.ConfirmacaoLigada && envio.Modo != ModoDoEnvioDeWhatsApp.Desligado;

        // Quando sai a confirmação deste dia: no dia útil anterior, a partir da hora escolhida e antes da hora limite.
        var diaDoEnvio = DiaUtilAnterior(data);
        var aindaVaiSair = AgoraNaClinica < diaDoEnvio.ToDateTime(RegraDaConfirmacaoPorWhatsApp.HoraLimite);
        var itens = linhas.Select(l =>
        {
            var m = mensagens.GetValueOrDefault(l.Id);
            // O aviso e o lembrete ("…-lembrete-1") são do mesmo horário; outra chave é do horário antigo (remarcado).
            if (m is not null && !m.ChaveDeIdempotencia.StartsWith(RegraDaConfirmacaoPorWhatsApp.Chave(l.Id, l.Data, l.Inicio), StringComparison.Ordinal))
            {
                m = null; // a mensagem era do horário antigo (remarcado)
            }

            var pedido = pedidos.GetValueOrDefault(l.Id);
            // "N horas antes" (dono, 21/11/2026): cada horário tem a sua hora de sair (N horas antes), até a hora da consulta.
            var consulta = l.Data.ToDateTime(l.Inicio);
            var vaiSair = config.HorasDeAntecedencia is not null ? AgoraNaClinica < consulta : aindaVaiSair;
            var estado = RegrasDaConfirmacao.Estado(new HorarioNaConfirmacao(l.Situacao, m?.Situacao, pedido?.Pedido ?? RespostaDoPaciente.Nenhuma,
                RegraDaConfirmacaoPorWhatsApp.QuemRecebe(SituacaoDoAgendamento.Agendado, l.ConsenteWhatsApp, l.Telefone), ligado, vaiSair,
                m?.Resposta ?? RespostaDoPaciente.Nenhuma));
            var previsto = estado != EstadoDaConfirmacao.VaiSair ? null
                : config.HorasDeAntecedencia is { } horas
                    ? (consulta.AddHours(-horas) is var quando && quando > AgoraNaClinica ? $"{quando.ToString("ddd dd/MM, HH:mm", PtBr)} ({horas} h antes)" : "na próxima rodada (das 7h às 20h)")
                    : $"{diaDoEnvio.ToString("ddd dd/MM", PtBr)}, a partir das {config.HoraDaConfirmacao:HH\\:mm}";
            return new ConfirmacaoDoHorario(l.Id, l.PacienteId, Paciente.NomeParaChamar(l.Nome, l.NomeSocial), l.Profissional, l.Data, l.Inicio, l.Situacao,
                m?.Situacao, m?.Resposta ?? RespostaDoPaciente.Nenhuma, m?.Motivo, previsto, m?.EnviadaEm, estado, pedido?.PedidoId,
                l.Situacao == SituacaoDoAgendamento.Confirmado ? l.ConfirmadoPorNome : null, l.ProfissionalId, l.ConvenioId,
                l.ConvenioId is { } cid ? nomesDosConvenios.GetValueOrDefault(cid) : null, l.TipoDeAtendimentoId);
        })
            .Where(filtro.Aceita)
            .OrderBy(i => RegrasDaConfirmacao.Grupo(i.Estado)).ThenBy(i => i.Estado).ThenBy(i => i.Inicio).ThenBy(i => i.Profissional, StringComparer.Create(PtBr, true))
            .ToList();
        return new ConfirmacoesDoDia(data, config.ConfirmacaoLigada, envio.Modo, itens, linhas.Count);
    }

    public async Task<IReadOnlyDictionary<Guid, SeloDoWhatsApp>> SelosAsync(IReadOnlyCollection<Guid> agendamentos, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver) && !Usuario.Pode(PermissoesDaRecepcao.VerPropriaAgenda))
        {
            throw new UnauthorizedAccessException(FraseSemPermissao(PermissoesDaRecepcao.Ver));
        }

        ArgumentNullException.ThrowIfNull(agendamentos);
        if (agendamentos.Count == 0)
        {
            return new Dictionary<Guid, SeloDoWhatsApp>();
        }

        var ids = agendamentos.Distinct().ToList();
        var mensagens = await UltimasConfirmacoesAsync(ids, ct).ConfigureAwait(false);
        var horarios = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => ids.Contains(a.Id)).Select(a => new { a.Id, a.Data, a.Inicio }), ct)
            .ConfigureAwait(false)).ToDictionary(a => a.Id);
        var pedidos = await PedidosAsync(ids, ct).ConfigureAwait(false);
        var selos = new Dictionary<Guid, SeloDoWhatsApp>();
        foreach (var (id, m) in mensagens)
        {
            if (horarios.TryGetValue(id, out var h) && m.ChaveDeIdempotencia == RegraDaConfirmacaoPorWhatsApp.Chave(id, h.Data, h.Inicio))
            {
                selos[id] = Selo(m);
            }
        }

        // O pedido aberto manda no selo até a secretária agir (mesmo vindo de mensagem de um horário que já mudou).
        foreach (var (id, p) in pedidos)
        {
            selos[id] = p.Pedido == RespostaDoPaciente.PediuCancelar
                ? new SeloDoWhatsApp("Pediu para cancelar", "atencao", "Pelo WhatsApp: cancele o horário ou fale com o paciente", p.PedidoId, "Pediu para cancelar", "atencao")
                : new SeloDoWhatsApp("Pediu para remarcar", "atencao", "Pelo WhatsApp: remarque ou fale com o paciente", p.PedidoId, "Pediu para remarcar", "atencao");
        }

        return selos;
    }

    public async Task<int> PendentesAsync(CancellationToken ct = default) =>
        !Usuario.Pode(PermissoesDaRecepcao.Ver)
            ? 0
            : await Dados.ContarAsync(Dados.Ler<MensagemRecebidaDoWhatsApp>().Where(r => r.PedeAcao && r.ResolvidaEm == null), ct).ConfigureAwait(false);

    public Task<Resultado<OfertaFeita>> OferecerVagaAsync(OfertaDeVagaPorWhatsApp oferta, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            ArgumentNullException.ThrowIfNull(oferta);
            var config = await ConfiguracaoAsync(paraAlterar: false, ct).ConfigureAwait(false);
            if (!config.OfertaDeVagaLigada || envio.Modo == ModoDoEnvioDeWhatsApp.Desligado || !envio.Configurado)
            {
                return new OfertaFeita(DesfechoDaOferta.Desligada, null, "A oferta por WhatsApp não está ligada: ligue para o paciente.");
            }

            var p = await ObterAsync(
                from c in Dados.Ler<Contraparte>().Where(c => c.Id == oferta.PacienteId && c.Tipo == TipoDeContraparte.Paciente)
                join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fichas
                from f in fichas.DefaultIfEmpty()
                select new { c.Nome, NomeSocial = f == null ? null : f.NomeSocial, c.Telefone, ConsenteWhatsApp = c.Consentimento.WhatsApp },
                "Paciente não encontrado: recarregue a tela.", "paciente", ct).ConfigureAwait(false);
            var profissional = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Id == oferta.ProfissionalId).Select(x => x.Nome),
                "Profissional não encontrado: recarregue a tela.", "profissional", ct).ConfigureAwait(false);
            if (!p.ConsenteWhatsApp)
            {
                return new OfertaFeita(DesfechoDaOferta.SemConsentimento, null, "O paciente não consentiu contato por WhatsApp: ligue para ele.");
            }

            var para = TelefoneCelular.Normalizar(p.Telefone);
            if (para is null)
            {
                return new OfertaFeita(DesfechoDaOferta.SemCelular, null, "Não há celular válido no cadastro: ligue para o paciente ou corrija a ficha.");
            }

            var clinica = await ExecutorDaConfirmacaoPorWhatsApp.NomeDaClinicaAsync(Dados, ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Falta o nome da clínica (Integrações › Dados da clínica): ele vai na mensagem.", "clinica");
            var chave = string.Create(CultureInfo.InvariantCulture,
                $"vaga-{oferta.PacienteId:N}-{oferta.ProfissionalId.ToString("N")[..8]}-{oferta.Data:yyyyMMdd}{oferta.Hora:HHmm}");
            var horario = new HorarioNaMensagem(RegraDaConfirmacaoPorWhatsApp.PrimeiroNome(Paciente.NomeParaChamar(p.Nome, p.NomeSocial)), clinica, profissional,
                oferta.Data, oferta.Hora);
            var mensagem = MensagemDeWhatsApp.Preparar(FinalidadeDaMensagem.OfertaDeVaga, chave, envio.NomeDoModelo(FinalidadeDaMensagem.OfertaDeVaga), para, null,
                oferta.PacienteId, oferta.ProfissionalId, oferta.ReferenciaId, oferta.Data, oferta.Hora, Autor, Agora);
            var feita = await new EntregaDoWhatsApp(Dados, envio, Relogio).EnviarAsync(mensagem, new PedidoDeWhatsApp(para, horario, chave), Autor, "whatsapp.oferta-de-vaga",
                nameof(Contraparte), oferta.PacienteId, $"Oferta por WhatsApp do horário de {oferta.Data:dd/MM/yyyy} às {oferta.Hora:HH\\:mm} com {profissional}", ct)
                .ConfigureAwait(false);
            return feita?.Situacao switch
            {
                null => new OfertaFeita(DesfechoDaOferta.JaOferecida, null, "Este horário já foi oferecido a este paciente."),
                SituacaoDaMensagem.GravadaEmArquivo => new OfertaFeita(DesfechoDaOferta.SoEmArquivo, feita.Id, "Gravada em arquivo (homologação): nada foi enviado ao paciente."),
                SituacaoDaMensagem.Falhou => new OfertaFeita(DesfechoDaOferta.Recusada, feita.Id, $"Não enviada. {feita.Motivo} Ligue para o paciente."),
                SituacaoDaMensagem.SemConfirmacao or SituacaoDaMensagem.Preparada => new OfertaFeita(DesfechoDaOferta.NaoSeSabe, feita.Id,
                    "Não deu para confirmar o envio: a mensagem pode ter saído. Não ofereça de novo; espere a resposta ou ligue."),
                _ => new OfertaFeita(DesfechoDaOferta.Enviada, feita.Id, "Oferta enviada pelo WhatsApp. A resposta do paciente chega na tela WhatsApp da recepção."),
            };
        }, ct);

    /// <summary>Quantos lembretes manuais uma consulta pode ter além do aviso (regras da Meta: sem spam, sem laço).</summary>
    public const int LembretesPorConsulta = 1;

    /// <summary>
    /// "Avisar" e "Lembrar de novo" da Rodada do dia (dono, 21/11/2026): a confirmação AGORA, à mão, para um horário. O mesmo modelo
    /// aprovado (utilidade) e a mesma entrega da confirmação automática; só com consentimento e celular; nunca sai sozinho. O
    /// primeiro é o aviso (a chave do horário: se o automático já mandou, este vira lembrete); depois, um lembrete só.
    /// </summary>
    public Task<Resultado<OfertaFeita>> AvisarAgoraAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            if (envio.Modo == ModoDoEnvioDeWhatsApp.Desligado || !envio.Configurado)
            {
                return new OfertaFeita(DesfechoDaOferta.Desligada, null, "O WhatsApp não está ligado no servidor: nada sai. Ligue para o paciente.");
            }

            var a = await ObterAsync(
                from x in Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId)
                join c in Dados.Ler<Contraparte>() on x.PacienteId equals c.Id
                join f in Dados.Ler<Paciente>() on x.PacienteId equals f.Id into fichas
                from f in fichas.DefaultIfEmpty()
                join p in Dados.Ler<ProfissionalDaClinica>() on x.ProfissionalId equals p.Id
                select new { x.Id, x.PacienteId, x.ProfissionalId, x.Data, x.Inicio, x.Situacao, c.Nome, NomeSocial = f == null ? null : f.NomeSocial, c.Telefone,
                    ConsenteWhatsApp = c.Consentimento.WhatsApp, Profissional = p.Nome },
                "Consulta não encontrada: recarregue a tela.", "agendamento", ct).ConfigureAwait(false);
            var sem = RegraDaConfirmacaoPorWhatsApp.QuemRecebe(a.Situacao, a.ConsenteWhatsApp, a.Telefone);
            if (sem != MotivoSemWhatsApp.Nenhum)
            {
                return new OfertaFeita(sem == MotivoSemWhatsApp.SemConsentimento ? DesfechoDaOferta.SemConsentimento : DesfechoDaOferta.SemCelular, null,
                    $"{RegraDaConfirmacaoPorWhatsApp.Rotulo(sem)}: nada sai pelo WhatsApp. Ligue para o paciente.");
            }

            if (a.Data.ToDateTime(a.Inicio) <= Agora.DateTime)
            {
                throw new RegraVioladaException("Esta consulta já passou.", "agendamento");
            }

            if (!RegraDaConfirmacaoPorWhatsApp.NoHorarioDeMensagem(TimeOnly.FromDateTime(Agora.DateTime)))
            {
                throw new RegraVioladaException("Fora do horário de mandar mensagem (das 7h às 20h): ligue, ou avise amanhã cedo.", "agendamento");
            }

            var baseDaChave = RegraDaConfirmacaoPorWhatsApp.Chave(a.Id, a.Data, a.Inicio);
            var feitas = await Dados.ContarAsync(Dados.Ler<MensagemDeWhatsApp>().Where(m => m.AgendamentoId == a.Id && m.ChaveDeIdempotencia.StartsWith(baseDaChave)), ct)
                .ConfigureAwait(false);
            if (feitas > LembretesPorConsulta)
            {
                throw new RegraVioladaException("Esta consulta já teve o aviso e o lembrete: ligue para o paciente.", "agendamento");
            }

            var chave = feitas == 0 ? baseDaChave : $"{baseDaChave}-lembrete-{feitas}";
            var clinica = await ExecutorDaConfirmacaoPorWhatsApp.NomeDaClinicaAsync(Dados, ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Falta o nome da clínica (Integrações › Dados da clínica): ele vai na mensagem.", "clinica");
            var para = TelefoneCelular.Normalizar(a.Telefone)!;
            var horario = new HorarioNaMensagem(RegraDaConfirmacaoPorWhatsApp.PrimeiroNome(Paciente.NomeParaChamar(a.Nome, a.NomeSocial)), clinica, a.Profissional, a.Data, a.Inicio);
            var mensagem = MensagemDeWhatsApp.Preparar(FinalidadeDaMensagem.ConfirmacaoDeHorario, chave, envio.NomeDoModelo(FinalidadeDaMensagem.ConfirmacaoDeHorario), para,
                a.Id, a.PacienteId, a.ProfissionalId, null, a.Data, a.Inicio, Autor, Agora);
            var feita = await new EntregaDoWhatsApp(Dados, envio, Relogio).EnviarAsync(mensagem, new PedidoDeWhatsApp(para, horario, chave), Autor,
                feitas == 0 ? "whatsapp.confirmacao-manual" : "whatsapp.lembrete", nameof(Agendamento), a.Id,
                $"{(feitas == 0 ? "Aviso" : "Lembrete")} por WhatsApp do horário de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}", ct).ConfigureAwait(false);
            return feita?.Situacao switch
            {
                null => new OfertaFeita(DesfechoDaOferta.JaOferecida, null, "Este aviso já saiu: espere a resposta ou ligue."),
                SituacaoDaMensagem.GravadaEmArquivo => new OfertaFeita(DesfechoDaOferta.SoEmArquivo, feita.Id, "Gravado em arquivo (homologação): nada foi enviado ao paciente."),
                SituacaoDaMensagem.Falhou => new OfertaFeita(DesfechoDaOferta.Recusada, feita.Id, $"Não enviado. {feita.Motivo} Ligue para o paciente."),
                SituacaoDaMensagem.SemConfirmacao or SituacaoDaMensagem.Preparada => new OfertaFeita(DesfechoDaOferta.NaoSeSabe, feita.Id,
                    "Não deu para confirmar o envio: a mensagem pode ter saído. Não avise de novo; espere a resposta ou ligue."),
                _ => new OfertaFeita(DesfechoDaOferta.Enviada, feita.Id, feitas == 0 ? "Aviso enviado pelo WhatsApp." : "Lembrete enviado pelo WhatsApp."),
            };
        }, ct);

    public Task<Resultado> RegistrarConsentimentoAsync(Guid pacienteId, string? origem, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            var o = origem?.Trim();
            if (string.IsNullOrEmpty(o))
            {
                throw new RegraVioladaException("Diga como o paciente aceitou (na recepção, por telefone, ficha assinada).", "origem");
            }

            var c = await ObterAsync(Dados.Consultar<Contraparte>().Where(x => x.Id == pacienteId && x.Tipo == TipoDeContraparte.Paciente),
                "Paciente não encontrado: recarregue a tela.", "paciente", ct).ConfigureAwait(false);
            if (!TelefoneCelular.EhCelular(c.Telefone))
            {
                throw new RegraVioladaException("Cadastre o celular do paciente primeiro (na ficha): sem celular, o WhatsApp não chega.", "telefone");
            }

            c.DefinirConsentimento(ConsentimentoDeComunicacao.Registrar(c.Consentimento.Email, true, c.Consentimento.Sms, o, Autor, Agora));
            Auditar("contraparte.consentimento", nameof(Contraparte), c.Id, $"Consentimento de {c.Nome}: WhatsApp (pela recepção)", o);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>A mensagem de confirmação mais recente de cada agendamento.</summary>
    private async Task<Dictionary<Guid, MensagemDeWhatsApp>> UltimasConfirmacoesAsync(List<Guid> agendamentos, CancellationToken ct)
    {
        if (agendamentos.Count == 0)
        {
            return [];
        }

        var todas = await Dados.ListarAsync(Dados.Ler<MensagemDeWhatsApp>()
            .Where(m => m.Finalidade == FinalidadeDaMensagem.ConfirmacaoDeHorario && m.AgendamentoId != null && agendamentos.Contains(m.AgendamentoId.Value)), ct)
            .ConfigureAwait(false);
        return todas.GroupBy(m => m.AgendamentoId!.Value).ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.CriadaEm).First());
    }

    /// <summary>O texto do selo É o estado; a cor só reforça.</summary>
    public static SeloDoWhatsApp Selo(MensagemDeWhatsApp m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return m.Resposta switch
        {
            RespostaDoPaciente.Confirmou => new("Confirmado pelo WhatsApp", "sucesso", m.RespondidaEm is { } em ? $"O paciente tocou em \"Confirmo\" ({em:dd/MM HH\\:mm})" : null,
                Marca: "Confirmou", TomDaMarca: "sucesso"),
            // O pedido aberto vira selo em SelosAsync; aqui, o pedido que a secretária já resolveu (mantido): diz o que houve.
            RespostaDoPaciente.PediuRemarcar or RespostaDoPaciente.PediuCancelar => DaSituacao(m) with
            {
                Tom = string.Empty,
                Apoio = m.Resposta == RespostaDoPaciente.PediuCancelar ? "Pediu para cancelar; a recepção já resolveu" : "Pediu para remarcar; a recepção já resolveu",
                // Resolvido: o cartão não marca mais nada (o horário já mostra o que a recepção fez).
                Marca = null,
                TomDaMarca = string.Empty,
            },
            _ => DaSituacao(m),
        };
    }

    private const string Aguardando = "Aguardando confirmação";

    private static SeloDoWhatsApp DaSituacao(MensagemDeWhatsApp m) => m.Situacao switch
    {
        SituacaoDaMensagem.Preparada => new("WhatsApp enviando", "info", null, Marca: Aguardando),
        SituacaoDaMensagem.Enviada => new("WhatsApp enviado", string.Empty, "A Meta aceitou; ainda não chegou ao celular", Marca: Aguardando),
        SituacaoDaMensagem.Entregue => new("WhatsApp entregue", string.Empty, "Chegou ao celular; sem resposta ainda", Marca: Aguardando),
        SituacaoDaMensagem.Lida => new("WhatsApp lido", "info", "Lido; sem resposta ainda", Marca: Aguardando),
        SituacaoDaMensagem.Falhou => new("WhatsApp não enviado", "erro", m.Motivo, Marca: "Não recebeu", TomDaMarca: "erro"),
        SituacaoDaMensagem.SemConfirmacao => new("WhatsApp sem confirmação", "atencao", "Pode ter saído; o sistema não reenvia sozinho", Marca: "Envio incerto", TomDaMarca: "atencao"),
        _ => new("WhatsApp só em arquivo", string.Empty, "Homologação: nada foi enviado ao paciente"),
    };

    private DateOnly DiaUtilAnterior(DateOnly data)
    {
        var d = data.AddDays(-1);
        for (var i = 0; i < 15 && !Calendario.EhDiaUtil(d); i++)
        {
            d = d.AddDays(-1);
        }

        return d;
    }

    private async Task<ConfiguracaoDoWhatsApp> ConfiguracaoAsync(bool paraAlterar, CancellationToken ct)
    {
        var consulta = paraAlterar ? Dados.Consultar<ConfiguracaoDoWhatsApp>() : Dados.Ler<ConfiguracaoDoWhatsApp>();
        var config = await Dados.PrimeiroAsync(consulta.Where(c => c.Id == ConfiguracaoDoWhatsApp.IdUnico), ct).ConfigureAwait(false);
        if (config is null)
        {
            config = ConfiguracaoDoWhatsApp.Padrao();
            if (paraAlterar)
            {
                Dados.Adicionar(config);
            }
        }

        return config;
    }
}
