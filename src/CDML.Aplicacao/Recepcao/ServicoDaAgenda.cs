using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// A agenda: a grade de cada profissional, os bloqueios e o ciclo de marcar (marcar, encaixar, remarcar, confirmar, cancelar).
/// As regras do horário moram em <see cref="RegrasDaAgenda"/>; aqui se lê o que elas precisam e se grava com a trilha.
/// </summary>
public sealed partial class ServicoDaAgenda(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    IAvisoDeVagaAoPaciente? avisoDeVaga = null)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDaAgenda
{
    /// <summary>A porta do aviso de vaga (desligada por padrão: não envia nada).</summary>
    private readonly IAvisoDeVagaAoPaciente _avisoDeVaga = avisoDeVaga ?? new AvisoDeVagaDesligado();

    public Task<Resultado> DefinirGradeAsync(DadosDaGrade dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var profissional = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == dados.ProfissionalId),
                "Profissional não encontrado: recarregue a tela.", "profissional", ct).ConfigureAwait(false);
            if (dados.UsuarioId is { } usuarioId)
            {
                await ConferirUsuarioParaLigarAsync(dados.ProfissionalId, usuarioId, ct).ConfigureAwait(false);
            }

            var turnos = (dados.Turnos ?? []).Select(t => new TurnoDaAgenda(t.Dia, t.Inicio, t.Fim, t.PausaDe, t.PausaAte)).ToList();
            var agenda = await Dados.PrimeiroAsync(Dados.Consultar<AgendaDoProfissional>().Where(a => a.Id == dados.ProfissionalId), ct).ConfigureAwait(false);
            // Segurança: ligar, trocar ou desligar o usuário de um profissional decide quem assina como ele; é de quem administra
            // os acessos (o Master), inclusive a primeira ligação (decisão do dono, 19/11). Salvar a grade sem mudar a ligação continua.
            var ligadoAntes = agenda?.UsuarioId;
            if (ligadoAntes != dados.UsuarioId && !Usuario.Pode(PermissoesDoAcesso.Gerenciar))
            {
                throw new CDML.Aplicacao.Financeiro.Servicos.SemPermissaoException(GestaoNaoAssina.FraseDaTroca);
            }

            if (agenda is null)
            {
                Dados.Adicionar(AgendaDoProfissional.Criar(dados.ProfissionalId, dados.DuracaoEmMinutos, turnos, dados.ProcedimentoDaConsulta, dados.UsuarioId, Autor, Agora));
            }
            else
            {
                agenda.Definir(dados.DuracaoEmMinutos, turnos, dados.ProcedimentoDaConsulta, dados.UsuarioId, Autor, Agora);
            }

            var dias = string.Join(", ", turnos.Select(t => $"{TurnoDaAgenda.NomeDoDia(t.Dia)} {t.Inicio:HH\\:mm}–{t.Fim:HH\\:mm}"));
            var ligacao = ligadoAntes == dados.UsuarioId ? string.Empty
                : $"; usuário ligado: {(ligadoAntes is null ? "nenhum" : ligadoAntes.ToString())} → {(dados.UsuarioId is null ? "nenhum" : dados.UsuarioId.ToString())}";
            Auditar("agenda.grade", nameof(AgendaDoProfissional), dados.ProfissionalId, $"Grade de {profissional.Nome}: {dados.DuracaoEmMinutos} min; {dias}{ligacao}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>Usuários e acessos (dono, 24/11/2026): criar o acesso e ligar o médico num lugar só. Só quem administra os acessos
    /// (o Master) liga, troca ou desliga; as mesmas travas da grade (a gestão não assina como médico; um usuário, um profissional).
    /// Sem grade ainda, a ligação fica guardada e a grade vem depois, na Agenda.</summary>
    public Task<Resultado> LigarUsuarioAsync(Guid profissionalId, Guid? usuarioId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoAcesso.Gerenciar, async () =>
        {
            var profissional = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == profissionalId),
                "Profissional não encontrado: recarregue a tela.", "profissional", ct).ConfigureAwait(false);
            if (usuarioId is { } u)
            {
                await ConferirUsuarioParaLigarAsync(profissionalId, u, ct).ConfigureAwait(false);
            }

            var agenda = await Dados.PrimeiroAsync(Dados.Consultar<AgendaDoProfissional>().Where(a => a.Id == profissionalId), ct).ConfigureAwait(false);
            var antes = agenda?.UsuarioId;
            if (antes == usuarioId)
            {
                return;
            }

            if (agenda is null)
            {
                Dados.Adicionar(AgendaDoProfissional.SoComUsuario(profissionalId, usuarioId!.Value, Autor, Agora));
            }
            else
            {
                agenda.LigarUsuario(usuarioId, Autor, Agora);
            }

            Auditar("agenda.usuario", nameof(AgendaDoProfissional), profissionalId,
                $"Usuário de {profissional.Nome}: {(antes is null ? "nenhum" : antes.ToString())} → {(usuarioId is null ? "nenhum" : usuarioId.ToString())}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>Usuários e acessos › Convidar pessoa › "profissional novo": cadastra o profissional e liga o usuário no mesmo
    /// salvamento (registro único no conselho; v95: sem especialidade).</summary>
    public Task<Resultado<Guid>> CadastrarProfissionalComUsuarioAsync(CDML.Aplicacao.Faturamento.DadosDoProfissional dados, Guid usuarioId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoAcesso.Gerenciar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var p = ProfissionalDaClinica.Criar(dados.Nome, dados.Conselho, dados.NumeroNoConselho, dados.UfDoConselho, dados.Cbo, null, null, Agora);
            var doMesmoConselho = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.JuntadoEmId == null && x.Conselho == p.Conselho && x.UfDoConselho == p.UfDoConselho)
                .Select(x => x.NumeroNoConselho), ct).ConfigureAwait(false);
            if (doMesmoConselho.Any(n => n == p.NumeroNoConselho || ProfissionaisParecidos.MesmoNumero(n, p.NumeroNoConselho)))
            {
                throw new RegraVioladaException($"Já existe profissional com {p.Conselho} {p.NumeroNoConselho}/{p.UfDoConselho}: escolha-o na lista.", "numeroNoConselho");
            }

            await ConferirUsuarioParaLigarAsync(p.Id, usuarioId, ct).ConfigureAwait(false);
            Dados.Adicionar(p);
            Dados.Adicionar(AgendaDoProfissional.SoComUsuario(p.Id, usuarioId, Autor, Agora));
            Auditar("profissional.criado", nameof(ProfissionalDaClinica), p.Id, $"Profissional {p.Nome} ({p.Conselho} {p.NumeroNoConselho}/{p.UfDoConselho}) cadastrado ao criar o acesso; usuário ligado: {usuarioId}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return p.Id;
        }, ct);

    private async Task ConferirUsuarioParaLigarAsync(Guid profissionalId, Guid usuarioId, CancellationToken ct)
    {
        var existe = await Dados.ExisteAsync(Dados.Ler<Usuario>().Where(u => u.Id == usuarioId && u.Ativo), ct).ConfigureAwait(false);
        if (!existe)
        {
            throw new RegraVioladaException("Este usuário não existe mais ou está desativado: escolha outro.", "usuario");
        }

        // Segurança: a gestão não se liga a um profissional (assinaria receita e atestado em nome dele). Salvar a grade sem
        // mudar a ligação (o profissional já ligado a si mesmo) continua.
        var ligadoHoje = await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(a => a.Id == profissionalId).Select(a => a.UsuarioId), ct).ConfigureAwait(false);
        if (usuarioId == Usuario.Id && ligadoHoje != usuarioId)
        {
            throw new RegraVioladaException(GestaoNaoAssina.FraseDoProprioUsuario, "usuario");
        }

        if (await Dados.ExisteAsync(GestaoNaoAssina.UsuariosDaGestao(Dados).Where(id => id == usuarioId), ct).ConfigureAwait(false))
        {
            throw new RegraVioladaException(GestaoNaoAssina.Frase, "usuario");
        }

        var outro = await Dados.PrimeiroAsync(
            from a in Dados.Ler<AgendaDoProfissional>().Where(a => a.UsuarioId == usuarioId && a.Id != profissionalId)
            join p in Dados.Ler<ProfissionalDaClinica>() on a.Id equals p.Id
            select p.Nome, ct).ConfigureAwait(false);
        if (outro is not null)
        {
            throw new RegraVioladaException($"Este usuário já está ligado a {outro}: um usuário é um profissional só.", "usuario");
        }
    }

    public Task<Resultado<Guid>> BloquearAsync(DadosDoBloqueio dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            if (dados.De is not { } de)
            {
                throw new RegraVioladaException("Informe o primeiro dia do bloqueio.", "de");
            }

            var ate = dados.Ate ?? de;
            string alcance = "a clínica toda";
            if (dados.ProfissionalId is { } pid)
            {
                alcance = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == pid).Select(p => p.Nome),
                    "Profissional não encontrado: recarregue a tela.", "profissional", ct).ConfigureAwait(false);
            }

            var bloqueio = BloqueioDaAgenda.Criar(dados.ProfissionalId, de, ate, dados.HoraDe, dados.HoraAte, dados.Motivo ?? string.Empty, Autor, Agora);
            Dados.Adicionar(bloqueio);
            var marcados = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.Data >= de && a.Data <= ate
                && (dados.ProfissionalId == null || a.ProfissionalId == dados.ProfissionalId)
                && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)), ct).ConfigureAwait(false);
            Auditar("agenda.bloqueio", nameof(BloqueioDaAgenda), bloqueio.Id,
                $"Agenda de {alcance} bloqueada de {de:dd/MM/yyyy} a {ate:dd/MM/yyyy}: {bloqueio.Motivo}" + (marcados > 0 ? $" ({marcados} horário(s) já marcados continuam)" : string.Empty));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return bloqueio.Id;
        }, ct);

    public Task<Resultado> RemoverBloqueioAsync(Guid bloqueioId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            var b = await ObterAsync(Dados.Consultar<BloqueioDaAgenda>().Where(x => x.Id == bloqueioId), "Bloqueio não encontrado.", null, ct).ConfigureAwait(false);
            b.Remover(Autor, Agora);
            Auditar("agenda.bloqueio-removido", nameof(BloqueioDaAgenda), b.Id, $"Bloqueio de {b.De:dd/MM/yyyy} a {b.Ate:dd/MM/yyyy} removido ({b.Motivo})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<AgendamentoMarcado>> MarcarAsync(DadosDoAgendamento dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var a = await MarcarSemSalvarAsync(dados, null, ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new AgendamentoMarcado(a.Id, await AvisosAsync(a, ct).ConfigureAwait(false), a.Encaixe);
        }, ct);

    /// <summary>
    /// Confere e acrescenta o agendamento (com a trilha), sem salvar: quem chama salva junto o resto do ato (a série, a saída da
    /// lista de espera). O tipo de atendimento do cadastro, quando vem, dá a natureza, a duração e o código.
    /// </summary>
    private async Task<Agendamento> MarcarSemSalvarAsync(DadosDoAgendamento dados, Guid? serieId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var paciente = await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == dados.PacienteId && c.Tipo == TipoDeContraparte.Paciente && c.Ativa),
            "Escolha o paciente (busque pelo nome, CPF ou telefone).", "paciente", ct).ConfigureAwait(false);
        var profissional = await ProfissionalAtivoAsync(dados.ProfissionalId, ct).ConfigureAwait(false);
        if (dados.ConvenioId is { } convenioId)
        {
            var ativo = await Dados.ExisteAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == convenioId && c.Situacao == SituacaoDoConvenio.Ativo), ct).ConfigureAwait(false);
            if (!ativo)
            {
                throw new RegraVioladaException("Este convênio não está atendendo (pausado ou encerrado): marque como particular ou fale com o faturamento.", "convenio");
            }
        }

        TipoDeAtendimentoDaAgenda? tipo = null;
        if (dados.TipoDeAtendimentoId is { } tipoId)
        {
            tipo = await ObterAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tipoId),
                "Tipo de atendimento não encontrado: recarregue a tela.", "tipo", ct).ConfigureAwait(false);
            if (!tipo.Ativo)
            {
                throw new RegraVioladaException($"O tipo \"{tipo.Nome}\" está desativado: escolha outro.", "tipo");
            }

            if (tipo.ForaDoSistema)
            {
                throw new RegraVioladaException(TipoDeAtendimentoDaAgenda.FraseForaDoSistema(tipo.Nome), "tipo");
            }
        }

        var agenda = await AgendaAsync(dados.ProfissionalId, ct).ConfigureAwait(false);
        var duracao = dados.DuracaoEmMinutos ?? tipo?.DuracaoEmMinutos ?? agenda?.DuracaoEmMinutos ?? 30;
        // v93 (Serviços e preços): o retorno não é um serviço à parte, é a regra da consulta. A consulta da especialidade marcada como
        // retorno fica Retorno (o preço e o "grátis em X dias" são do retorno), com o tipo da consulta (a duração e a especialidade).
        var natureza = tipo is { Natureza: TipoDeAgendamento.Consulta } && dados.Tipo == TipoDeAgendamento.Retorno ? TipoDeAgendamento.Retorno
            : tipo?.Natureza ?? dados.Tipo;
        var codigo = string.IsNullOrWhiteSpace(dados.CodigoDoProcedimento) ? tipo?.CodigoDoProcedimento : dados.CodigoDoProcedimento;
        var pedido = new HorarioPedido(dados.ProfissionalId, dados.Data, dados.Inicio, duracao, dados.Encaixe);
        var encaixe = await ConferirAsync(pedido, agenda, ct).ConfigureAwait(false);
        // v92: o cartão ou a assistência sem ANS vira particular com a tabela dele (sem guia e sem as travas do convênio).
        var (convenio, tabelaDoConvenio) = await ConvenioSemTiss.SepararAsync(Dados, dados.ConvenioId, ct).ConfigureAwait(false);
        await TravasDoConvenio.ConferirAsync(Dados, dados.PacienteId, convenio, dados.Data, natureza, tipo?.Id, null, ct).ConfigureAwait(false);
        var a = Agendamento.Marcar(dados.PacienteId, dados.ProfissionalId, dados.Data, dados.Inicio, duracao, natureza, convenio, encaixe,
            codigo, dados.Observacao, Autor, Agora, tipo?.Id, serieId, tabelaDoConvenio);
        Dados.Adicionar(a);
        Auditar(encaixe ? "agenda.encaixe" : "agenda.marcado", nameof(Agendamento), a.Id,
            $"{tipo?.Nome ?? Agendamento.Rotulo(a.Tipo)} de {paciente.Nome} com {profissional} em {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}{(a.Encaixe ? " (encaixe)" : string.Empty)}"
            + (serieId is null ? string.Empty : " (série)"));
        await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false);
        return a;
    }

    public Task<Resultado<AgendamentoMarcado>> RemarcarAsync(Guid agendamentoId, DateOnly data, TimeOnly inicio, bool encaixe, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
            var agenda = await AgendaAsync(a.ProfissionalId, ct).ConfigureAwait(false);
            var antes = $"{a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}";
            var pedido = new HorarioPedido(a.ProfissionalId, data, inicio, a.DuracaoEmMinutos, encaixe, a.Id);
            encaixe = await ConferirAsync(pedido, agenda, ct).ConfigureAwait(false);
            await TravasDoConvenio.ConferirAsync(Dados, a.PacienteId, a.ConvenioId, data, a.Tipo, a.TipoDeAtendimentoId, a.Id, ct).ConfigureAwait(false);
            a.Remarcar(data, inicio, a.DuracaoEmMinutos, encaixe);
            Auditar("agenda.remarcado", nameof(Agendamento), a.Id, $"Remarcado de {antes} para {data:dd/MM/yyyy} às {inicio:HH\\:mm}{(encaixe ? " (encaixe)" : string.Empty)}");
            await FecharPedidosDoHorarioAsync(a, DesfechoDoPedido.HorarioRemarcado, ct).ConfigureAwait(false);
            await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new AgendamentoMarcado(a.Id, await AvisosAsync(a, ct).ConfigureAwait(false), a.Encaixe);
        }, ct);

    public Task<Resultado> ConfirmarAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
            a.Confirmar(Autor, Agora);
            Auditar("agenda.confirmado", nameof(Agendamento), a.Id, $"Presença confirmada para {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}");
            await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false); // v104: marcado antes do preço, a conta nasce na confirmação
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> CancelarAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
            a.Cancelar(motivo ?? string.Empty, Autor, Agora);
            Auditar("agenda.cancelado", nameof(Agendamento), a.Id, $"Horário de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm} cancelado", a.MotivoDoCancelamento);
            await FecharPedidosDoHorarioAsync(a, DesfechoDoPedido.HorarioCancelado, ct).ConfigureAwait(false);
            await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private async Task<string> ProfissionalAtivoAsync(Guid profissionalId, CancellationToken ct)
    {
        var p = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Id == profissionalId).Select(x => new { x.Nome, x.Ativo }),
            "Escolha o profissional.", "profissional", ct).ConfigureAwait(false);
        return p.Ativo ? p.Nome : throw new RegraVioladaException($"{p.Nome} está desativado: não recebe agendamento novo.", "profissional");
    }

    /// <summary>v91: a agenda de quem atende é o horário da clínica (a grade própria saiu); a duração padrão é a da clínica.</summary>
    private async Task<AgendaDoProfissional?> AgendaAsync(Guid profissionalId, CancellationToken ct) =>
        await GradeDaClinica.DoProfissionalAsync(Dados, profissionalId, ct).ConfigureAwait(false);

    private Task<Agendamento> AgendamentoAsync(Guid id, CancellationToken ct) =>
        ObterAsync(Dados.Consultar<Agendamento>().Where(a => a.Id == id), "Agendamento não encontrado: recarregue a agenda.", null, ct);

    /// <summary>Confere o horário e diz se ele fica como encaixe: só o pedido de encaixe que precisa ser (RegrasDaAgenda.PrecisaDeEncaixe).</summary>
    private async Task<bool> ConferirAsync(HorarioPedido pedido, AgendaDoProfissional? agenda, CancellationToken ct)
    {
        var data = pedido.Data;
        var doDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == pedido.ProfissionalId && a.Data == data), ct).ConfigureAwait(false);
        var bloqueios = await BloqueiosAtivosAsync(data, data, ct).ConfigureAwait(false);
        RegrasDaAgenda.Conferir(pedido, agenda, doDia, bloqueios, Feriado(data), AgoraNaClinica);
        return pedido.Encaixe && RegrasDaAgenda.PrecisaDeEncaixe(pedido, agenda, doDia);
    }

    private async Task<IReadOnlyList<string>> AvisosAsync(Guid pacienteId, Guid? convenioId, DateOnly data, CancellationToken ct)
    {
        if (convenioId is null)
        {
            return [];
        }

        var carteirinhas = (await CarteirinhasAsync([pacienteId], ct).ConfigureAwait(false)).Select(c => c.ParaAviso());
        return RegrasDaAgenda.AvisoDeCarteirinha(convenioId, carteirinhas, data) is { } aviso ? [aviso] : [];
    }

    /// <summary>
    /// Os avisos do horário marcado (ou remarcado): a carteirinha e, quando o cadastro do convênio pede autorização para o que foi
    /// marcado, a pendência de autorização do convênio (ou a autorizada que não cobre mais o dia).
    /// </summary>
    private async Task<IReadOnlyList<string>> AvisosAsync(Agendamento a, CancellationToken ct)
    {
        var avisos = (await AvisosAsync(a.PacienteId, a.ConvenioId, a.Data, ct).ConfigureAwait(false)).ToList();
        if (a.ConvenioId is not { } convenioId)
        {
            return avisos;
        }

        var convenio = await Dados.PrimeiroAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == convenioId), ct).ConfigureAwait(false);
        var consulta = await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(x => x.Id == a.ProfissionalId).Select(x => x.ProcedimentoDaConsulta), ct).ConfigureAwait(false);
        if (!RegrasDaAutorizacaoPrevia.Exige(convenio, RegrasDaAutorizacaoPrevia.CodigoDoHorario(a.Tipo, a.CodigoDoProcedimento, consulta)))
        {
            return avisos;
        }

        var registro = await Dados.PrimeiroAsync(Dados.Ler<AutorizacaoDoAgendamento>().Where(r => r.AgendamentoId == a.Id), ct).ConfigureAwait(false);
        var estado = RegrasDaAutorizacaoPrevia.Estado(registro, a.ConvenioId, a.Data);
        if (RegrasDaAutorizacaoPrevia.PedeAcao(estado))
        {
            avisos.Add(estado == EstadoDaAutorizacaoPrevia.VenceAntesDoDia
                ? $"A autorização do convênio vence antes de {a.Data:dd/MM}: peça de novo ao convênio."
                : "O convênio pede autorização para este atendimento: peça ao convênio antes do dia.");
        }

        return avisos;
    }
}
