using System.Globalization;
using System.Security.Cryptography;
using System.Text;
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
            .Select(m => new ModeloNaTela(m.Finalidade, envio.NomeDoModelo(m.Finalidade), m.Idioma, m.Categoria, m.Corpo, m.Botoes, m.Rodape)).ToList();
        return new EstadoDoWhatsApp(envio.Modo, envio.Configurado, envio.NumeroExibido, envio.Pendencias, config.ConfirmacaoLigada, config.HoraDaConfirmacao,
            config.OfertaDeVagaLigada, config.AlteradaEm, string.IsNullOrEmpty(config.AlteradaPorNome) ? null : config.AlteradaPorNome, modelos,
            teste is null ? null : new UltimoTesteDoWhatsApp(teste.CriadaEm, teste.CriadaPorNome, teste.TelefoneMascarado, teste.Situacao, teste.Motivo),
            EnderecoDoWebhook);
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
            Auditar("whatsapp.configuracao", nameof(ConfiguracaoDoWhatsApp), config.Id,
                $"Confirmação automática por WhatsApp {(dados.ConfirmacaoLigada ? "ligada" : "desligada")} (envio às {hora:HH\\:mm} do dia útil anterior); " +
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
            select new { a.Id, a.Data, a.Inicio, Profissional = p.Nome }, ct).ConfigureAwait(false))
            .ToDictionary(x => x.Id, x => (Horario: $"{x.Data.ToString("ddd dd/MM", PtBr)} às {x.Inicio:HH\\:mm}", x.Profissional));

        return linhas
            .OrderByDescending(l => l.Pendente).ThenByDescending(l => l.RecebidaEm)
            .Select(l => new MensagemDoPacienteNaTela(l.Id, l.RecebidaEm, l.PacienteId,
                l.PacienteId is { } p && nomes.TryGetValue(p, out var nome) ? nome : "Número não cadastrado",
                TelefoneCelular.Mascarar(l.Telefone), l.AgendamentoId,
                l.AgendamentoId is { } ag && horarios.TryGetValue(ag, out var h) ? h.Horario : null,
                l.AgendamentoId is { } ag2 && horarios.TryGetValue(ag2, out var h2) ? h2.Profissional : null, l.Tipo, l.Interpretacao,
                l.Texto, l.Efeito, l.PedeAcao, l.ResolvidaEm, l.ResolvidaPorNome))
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

    public async Task<ConfirmacoesDoDia> ConfirmacoesAsync(DateOnly data, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var config = await ConfiguracaoAsync(paraAlterar: false, ct).ConfigureAwait(false);
        var linhas = await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => a.Data == data && a.Situacao != SituacaoDoAgendamento.Cancelado)
            join c in Dados.Ler<Contraparte>() on a.PacienteId equals c.Id
            join f in Dados.Ler<Paciente>() on a.PacienteId equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            join p in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals p.Id
            select new { a.Id, a.PacienteId, a.Data, a.Inicio, a.Situacao, c.Nome, NomeSocial = f == null ? null : f.NomeSocial, c.Telefone,
                ConsenteWhatsApp = c.Consentimento.WhatsApp, Profissional = p.Nome }, ct).ConfigureAwait(false);
        var ids = linhas.Select(l => l.Id).ToList();
        var mensagens = await UltimasConfirmacoesAsync(ids, ct).ConfigureAwait(false);

        // Quando sai a confirmação deste dia: no dia útil anterior, a partir da hora escolhida.
        var diaDoEnvio = DiaUtilAnterior(data);
        var itens = linhas.OrderBy(l => l.Inicio).ThenBy(l => l.Profissional, StringComparer.Create(PtBr, true)).Select(l =>
        {
            var m = mensagens.GetValueOrDefault(l.Id);
            var chaveAtual = RegraDaConfirmacaoPorWhatsApp.Chave(l.Id, l.Data, l.Inicio);
            if (m is not null && m.ChaveDeIdempotencia != chaveAtual)
            {
                m = null; // a mensagem era do horário antigo (remarcado)
            }

            var motivo = RegraDaConfirmacaoPorWhatsApp.QuemRecebe(l.Situacao, l.ConsenteWhatsApp, l.Telefone);
            string? semEnvio = null, previsto = null;
            if (m is null)
            {
                if (motivo is MotivoSemWhatsApp.SemConsentimento or MotivoSemWhatsApp.SemCelular)
                {
                    semEnvio = RegraDaConfirmacaoPorWhatsApp.Rotulo(motivo);
                }
                else if (motivo == MotivoSemWhatsApp.Nenhum)
                {
                    var limite = diaDoEnvio.ToDateTime(RegraDaConfirmacaoPorWhatsApp.HoraLimite);
                    previsto = !config.ConfirmacaoLigada
                        ? null
                        : AgoraNaClinica < limite
                            ? $"{diaDoEnvio.ToString("ddd dd/MM", PtBr)}, a partir das {config.HoraDaConfirmacao:HH\\:mm}"
                            : null;
                    semEnvio = previsto is null ? config.ConfirmacaoLigada ? "Não saiu a tempo: confirme por telefone" : "Confirmação automática desligada" : null;
                }
            }

            return new ConfirmacaoDoHorario(l.Id, l.PacienteId, Paciente.NomeParaChamar(l.Nome, l.NomeSocial), l.Profissional, l.Data, l.Inicio, l.Situacao,
                m?.Situacao, m?.Resposta ?? RespostaDoPaciente.Nenhuma, m?.Motivo, semEnvio, previsto, m?.EnviadaEm);
        }).ToList();
        return new ConfirmacoesDoDia(data, config.ConfirmacaoLigada, envio.Modo, itens);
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
        var selos = new Dictionary<Guid, SeloDoWhatsApp>();
        foreach (var (id, m) in mensagens)
        {
            if (horarios.TryGetValue(id, out var h) && m.ChaveDeIdempotencia == RegraDaConfirmacaoPorWhatsApp.Chave(id, h.Data, h.Inicio))
            {
                selos[id] = Selo(m);
            }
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
            RespostaDoPaciente.Confirmou => new("Confirmado pelo WhatsApp", "sucesso", m.RespondidaEm is { } em ? $"O paciente tocou em \"Confirmo\" ({em:dd/MM HH\\:mm})" : null),
            RespostaDoPaciente.PediuRemarcar => new("Pediu para remarcar", "atencao", "O paciente tocou em \"Preciso remarcar\": ligue e remarque"),
            _ => m.Situacao switch
            {
                SituacaoDaMensagem.Preparada => new("WhatsApp enviando", "info", null),
                SituacaoDaMensagem.Enviada => new("WhatsApp enviado", string.Empty, "A Meta aceitou; ainda não chegou ao celular"),
                SituacaoDaMensagem.Entregue => new("WhatsApp entregue", string.Empty, "Chegou ao celular; sem resposta ainda"),
                SituacaoDaMensagem.Lida => new("WhatsApp lido", "info", "Lido; sem resposta ainda"),
                SituacaoDaMensagem.Falhou => new("WhatsApp não enviado", "erro", m.Motivo),
                SituacaoDaMensagem.SemConfirmacao => new("WhatsApp sem confirmação", "atencao", "Pode ter saído; o sistema não reenvia. Confirme por telefone"),
                _ => new("WhatsApp só em arquivo", string.Empty, "Homologação: nada foi enviado ao paciente"),
            },
        };
    }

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
