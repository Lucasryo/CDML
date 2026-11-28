using System.Globalization;
using System.Text.Json;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Crm;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Crm;

/// <summary>
/// A caixa de conversas do CRM. Uma conversa é um paciente (ou um número fora do cadastro), e reúne o que já existe: a
/// confirmação da agenda (MensagemDeWhatsApp), os envios do CRM e as respostas do paciente pelo webhook. Nada é duplicado:
/// a conversa só lê; o estado dela (lida até, quem cuida, encerrada) mora em <see cref="ConversaDoCrm"/>. Responder passa pela fila
/// do CRM com as regras da Meta: texto livre só nas 24 h desde a última mensagem do paciente; fora disso, só modelo aprovado;
/// sempre com o consentimento do paciente. A ficha ao lado traz só o que a recepção confere (nada de dado clínico).
/// </summary>
public sealed partial class ServicoDoWhatsAppDoCrm
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>A janela de atendimento da Meta: texto livre só até 24 h depois da última mensagem do paciente.</summary>
    public static readonly TimeSpan JanelaDeAtendimento = TimeSpan.FromHours(24);

    private sealed record Linha(string Chave, Guid? PacienteId, string? Telefone, bool DoPaciente, string Texto, DateTimeOffset Quando, string? Situacao, bool Falhou,
        string? Origem, Guid Id, RespostaDoPaciente Resposta = RespostaDoPaciente.Nenhuma, bool DaAgenda = false);

    public static string ChaveDoPaciente(Guid pacienteId) => $"p:{pacienteId:N}";

    /// <summary>O nome que a recepção lê no balão da mensagem automática (nunca a chave técnica do modelo).</summary>
    public static string NomeHumano(FinalidadeDoModeloDoCrm finalidade) => finalidade switch
    {
        FinalidadeDoModeloDoCrm.ConfirmacaoDeConsulta => "Confirmação da consulta",
        FinalidadeDoModeloDoCrm.LembreteDeConsulta => "Lembrete da consulta",
        FinalidadeDoModeloDoCrm.Retorno => "Convite de retorno",
        FinalidadeDoModeloDoCrm.Reativacao => "Convite para voltar",
        _ => "Modelo da clínica",
    };

    private static string NomeHumano(FinalidadeDaMensagem finalidade) => finalidade switch
    {
        FinalidadeDaMensagem.ConfirmacaoDeHorario => "Confirmação do horário",
        FinalidadeDaMensagem.OfertaDeVaga => "Oferta de horário",
        FinalidadeDaMensagem.ConviteDeRetencao => "Convite para voltar",
        _ => "Mensagem da clínica",
    };

    public async Task<CaixaDeConversas> ConversasAsync(string? busca, FiltroDasConversas filtro, bool soNaoLidas, CancellationToken ct = default)
    {
        Exigir(PermissoesDaRecepcao.Ver);
        var linhas = await LinhasAsync(null, ct).ConfigureAwait(false);
        var nomes = await NomesAsync(linhas.Where(l => l.PacienteId is not null).Select(l => l.PacienteId!.Value).Distinct().ToList(), ct).ConfigureAwait(false);
        var estados = (await Dados.ListarAsync(Dados.Ler<ConversaDoCrm>(), ct).ConfigureAwait(false)).ToDictionary(l => l.Chave);
        var todas = new List<ConversaNaLista>();
        foreach (var g in linhas.GroupBy(l => l.Chave))
        {
            var ordenadas = g.OrderBy(l => l.Quando).ToList();
            var ultima = ordenadas[^1];
            var pacienteId = ordenadas.Select(l => l.PacienteId).FirstOrDefault(p => p is not null);
            var telefone = ordenadas.Select(l => l.Telefone).FirstOrDefault(t => t is not null);
            var nome = pacienteId is { } p && nomes.TryGetValue(p, out var n) ? n : "Número fora do cadastro";
            var estado = estados.GetValueOrDefault(g.Key);
            var naoLidas = ordenadas.Count(l => l.DoPaciente && l.Quando > (estado?.LidaAte ?? DateTimeOffset.MinValue));
            var encerrada = estado?.EstaEncerrada(ordenadas.Where(l => l.DoPaciente).Select(l => (DateTimeOffset?)l.Quando).LastOrDefault()) ?? false;
            var (situacao, tom) = SituacaoDa(ordenadas, estado, encerrada);
            todas.Add(new ConversaNaLista(g.Key, pacienteId, nome, TelefoneCelular.Mascarar(telefone), Resumo(ultima.Texto), ultima.DoPaciente, ultima.Quando, naoLidas,
                ultima.DoPaciente, situacao, tom, estado?.ResponsavelNome, encerrada, estado?.ResponsavelId));
        }

        var eu = Usuario.Id;
        bool DaAba(ConversaNaLista c, FiltroDasConversas f) => f switch
        {
            FiltroDasConversas.Encerradas => c.Encerrada,
            FiltroDasConversas.Minhas => !c.Encerrada && eu is not null && c.ResponsavelId == eu,
            _ => !c.Encerrada,
        };

        var termo = (busca ?? string.Empty).Trim();
        var digitos = new string(termo.Where(char.IsDigit).ToArray());
        var lista = todas
            .Where(c => DaAba(c, filtro))
            .Where(c => !soNaoLidas || c.NaoLidas > 0)
            .Where(c => termo.Length == 0 || c.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase)
                || (digitos.Length >= 4 && c.TelefoneMascarado.Replace("-", string.Empty, StringComparison.Ordinal).EndsWith(digitos, StringComparison.Ordinal)))
            .OrderByDescending(c => c.NaoLidas > 0).ThenByDescending(c => c.Quando).ToList();
        return new CaixaDeConversas(lista, todas.Count(c => DaAba(c, FiltroDasConversas.Todas)), todas.Count(c => DaAba(c, FiltroDasConversas.Minhas)),
            todas.Count(c => c.Encerrada), todas.Count(c => !c.Encerrada && c.NaoLidas > 0));
    }

    public async Task<ConversaAberta?> ConversaAsync(string chave, CancellationToken ct = default)
    {
        Exigir(PermissoesDaRecepcao.Ver);
        var linhas = (await LinhasAsync(chave, ct).ConfigureAwait(false)).OrderBy(l => l.Quando).ToList();
        var pacienteId = PacienteDaChave(chave) ?? linhas.Select(l => l.PacienteId).FirstOrDefault(p => p is not null);
        if (linhas.Count == 0 && pacienteId is null) return null;
        var contato = pacienteId is { } pid ? await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pid), ct).ConfigureAwait(false) : null;
        if (linhas.Count == 0 && contato is null) return null;
        var telefone = linhas.Select(l => l.Telefone).FirstOrDefault(t => t is not null) ?? TelefoneCelular.Normalizar(contato?.Telefone);
        var ultimaDoPaciente = linhas.Where(l => l.DoPaciente).Select(l => (DateTimeOffset?)l.Quando).LastOrDefault();
        var janela = ultimaDoPaciente is { } u && u + JanelaDeAtendimento > Agora ? u + JanelaDeAtendimento : (DateTimeOffset?)null;
        var modelos = await ModelosSemPermissaoAsync(true, ct).ConfigureAwait(false);
        var estado = await Dados.PrimeiroAsync(Dados.Ler<ConversaDoCrm>().Where(c => c.Chave == chave), ct).ConfigureAwait(false);
        var encerrada = estado?.EstaEncerrada(ultimaDoPaciente) ?? false;
        var (situacao, tom) = linhas.Count == 0 ? ("Sem mensagens", string.Empty) : SituacaoDa(linhas, estado, encerrada);
        var consentiu = contato is { Consentimento: { WhatsApp: true, RegistradoEm: not null } };
        var ficha = contato is null ? null : await FichaAsync(contato, telefone, consentiu, ct).ConfigureAwait(false);
        return new ConversaAberta(chave, pacienteId, contato?.Nome ?? "Número fora do cadastro", TelefoneCelular.Mascarar(telefone),
            linhas.Select(l => new MensagemNaConversa(l.Id, l.DoPaciente, l.Texto, l.Quando, l.Situacao, l.Falhou, l.Origem)).ToList(),
            janela, consentiu, !whatsApp.Real, modelos, linhas.Any(l => l.DaAgenda) ? "Agendamento" : "Relacionamento", estado?.ResponsavelNome,
            estado?.ResponsavelId, encerrada, situacao, tom, ficha);
    }

    public Task<Resultado> MarcarLidaAsync(string chave, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Ver, async () =>
        {
            var c = ChaveValida(chave);
            // Lida até a mais nova que a pessoa viu: o horário da Meta pode vir um pouco à frente do relógio do servidor.
            var ultima = (await LinhasAsync(c, ct).ConfigureAwait(false)).Where(l => l.DoPaciente).Select(l => (DateTimeOffset?)l.Quando).Max();
            var ate = ultima is { } u && u > Agora ? u : Agora;
            (await EstadoAsync(c, ct).ConfigureAwait(false)).Ler(ate, Autor.Nome);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> AssumirAsync(string chave, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var c = ChaveValida(chave);
            (await EstadoAsync(c, ct).ConfigureAwait(false)).DefinirResponsavel(Usuario.Id, Autor.Nome);
            Auditar("crm.conversa.assumir", nameof(ConversaDoCrm), null, $"{Autor.Nome} assumiu a conversa {Mascara(c)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<AtendenteDoCrm>> EquipeAsync(CancellationToken ct = default)
    {
        Exigir(PermissoesDaRecepcao.Agendar);
        return (await Dados.ListarAsync(Dados.Ler<Usuario>().Where(u => u.Ativo).OrderBy(u => u.Nome).Select(u => new { u.Id, u.Nome }), ct).ConfigureAwait(false))
            .Select(u => new AtendenteDoCrm(u.Id, u.Nome)).ToList();
    }

    public Task<Resultado> TransferirAsync(string chave, Guid usuarioId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var c = ChaveValida(chave);
            var nome = await Dados.PrimeiroAsync(Dados.Ler<Usuario>().Where(u => u.Id == usuarioId && u.Ativo).Select(u => u.Nome), ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Escolha uma pessoa ativa da equipe.", "responsavel");
            (await EstadoAsync(c, ct).ConfigureAwait(false)).DefinirResponsavel(usuarioId, nome);
            Auditar("crm.conversa.transferir", nameof(ConversaDoCrm), null, $"{Autor.Nome} passou a conversa {Mascara(c)} para {nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> EncerrarAsync(string chave, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var c = ChaveValida(chave);
            (await EstadoAsync(c, ct).ConfigureAwait(false)).Encerrar(Autor, Agora);
            Auditar("crm.conversa.encerrar", nameof(ConversaDoCrm), null, $"{Autor.Nome} encerrou a conversa {Mascara(c)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<string>> ResumoAsync(string chave, CancellationToken ct = default)
    {
        var c = await ConversaAsync(chave, ct).ConfigureAwait(false);
        if (c is null) return ["Conversa não encontrada."];
        var frases = new List<string>();
        var daClinica = c.Mensagens.Where(m => !m.DoPaciente).ToList();
        var doPaciente = c.Mensagens.Where(m => m.DoPaciente).ToList();
        frases.Add($"{c.Mensagens.Count} mensagem(ns): {daClinica.Count} da clínica e {doPaciente.Count} do paciente.");
        if (daClinica.Count > 0) frases.Add($"Última da clínica em {Quando(daClinica[^1].Quando)}: \"{Resumo(daClinica[^1].Texto)}\" ({daClinica[^1].Situacao ?? "registrada"}).");
        if (doPaciente.Count > 0) frases.Add($"Última do paciente em {Quando(doPaciente[^1].Quando)}: \"{Resumo(doPaciente[^1].Texto)}\".");
        frases.Add(c.JanelaAte is { } j ? $"Janela de 24 h aberta até {Quando(j)}: dá para responder com texto." : "Janela de 24 h fechada: só modelo aprovado.");
        frases.Add(c.Consentiu ? "O paciente autorizou mensagens pelo WhatsApp." : "Sem o consentimento de WhatsApp registrado: nada sai até registrar na ficha.");
        if (c.Ficha is { Horarios.Count: > 0 } fh && fh.Horarios[0] is var h) frases.Add($"Próximo horário: {h.Data.ToString("dd/MM", Br)} às {h.Inicio.ToString("HH:mm", Br)}, {h.Tipo.ToLowerInvariant()} com {h.Profissional} ({h.Situacao.ToLowerInvariant()}).");
        if (c.Ficha is { ParaResolver.Count: > 0 } f) frases.Add("Para resolver: " + string.Join("; ", f.ParaResolver) + ".");
        frases.Add(c.Responsavel is { } r ? $"Quem cuida: {r}." : "Ninguém assumiu a conversa ainda.");
        return frases;
    }

    public Task<Resultado<EnvioDoCrmNaTela>> ResponderAsync(string chave, string texto, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var conversa = await ConversaAsync(chave, ct).ConfigureAwait(false) ?? throw new RegraVioladaException("Conversa não encontrada: recarregue.", "conversa");
            if (conversa.JanelaAte is null)
            {
                throw new RegraVioladaException("Passaram 24 horas desde a última mensagem do paciente: pela regra do WhatsApp, só um modelo aprovado pode ser enviado agora.", "texto");
            }

            var para = await TelefoneDaConversaAsync(chave, conversa.PacienteId, ct).ConfigureAwait(false);
            await ConferirRegrasDaMetaAsync(para, conversa.PacienteId, CategoriaDoModeloDoCrm.Utilidade, ct, respostaNaJanela: true).ConfigureAwait(false);
            var envio = EnvioDeWhatsAppDoCrm.EnfileirarTexto($"crm:texto:{Guid.NewGuid():N}", para, conversa.PacienteId, texto, Autor, Agora);
            Dados.Adicionar(envio);
            Auditar("crm.conversa.resposta", nameof(EnvioDeWhatsAppDoCrm), envio.Id, $"Resposta escrita na conversa com {envio.ParaMascarado}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return NaTela(await DespacharAsync(envio, ct).ConfigureAwait(false));
        }, ct);

    public Task<Resultado<EnvioDoCrmNaTela>> ResponderComModeloAsync(string chave, Guid modeloId, IReadOnlyDictionary<string, string> variaveis, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var conversa = await ConversaAsync(chave, ct).ConfigureAwait(false) ?? throw new RegraVioladaException("Conversa não encontrada: recarregue.", "conversa");
            var modelo = await ObterAsync(Dados.Ler<ModeloDeWhatsAppDoCrm>().Where(m => m.Id == modeloId && m.Ativo), "Escolha um modelo ativo.", "modelo", ct).ConfigureAwait(false);
            var para = await TelefoneDaConversaAsync(chave, conversa.PacienteId, ct).ConfigureAwait(false);
            await ConferirRegrasDaMetaAsync(para, conversa.PacienteId, modelo.Categoria, ct).ConfigureAwait(false);
            var valores = (variaveis ?? new Dictionary<string, string>()).ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal);
            var texto = modelo.Preencher(valores);
            var envio = EnvioDeWhatsAppDoCrm.Enfileirar($"crm:conversa:{Guid.NewGuid():N}", modelo, para, conversa.PacienteId, null,
                JsonSerializer.Serialize(modelo.Variaveis.ToDictionary(v => v, v => valores[v].Trim())), texto, Autor, Agora);
            Dados.Adicionar(envio);
            Auditar("crm.conversa.modelo", nameof(EnvioDeWhatsAppDoCrm), envio.Id, $"Modelo {modelo.Nome} mandado na conversa com {envio.ParaMascarado}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return NaTela(await DespacharAsync(envio, ct).ConfigureAwait(false));
        }, ct);

    // ───────────── O estado e a ficha ─────────────

    private static string ChaveValida(string? chave)
    {
        var c = (chave ?? string.Empty).Trim();
        if (c.Length is 0 or > ConversaDoCrm.ChaveMaxima || (PacienteDaChave(c) is null && TelefoneDaChave(c) is not { Length: >= 10 }))
        {
            throw new RegraVioladaException("Conversa não encontrada: recarregue.", "conversa");
        }

        return c;
    }

    private static string Mascara(string chave) => TelefoneDaChave(chave) is { } t ? TelefoneCelular.Mascarar(t) : "do paciente";

    private async Task<ConversaDoCrm> EstadoAsync(string chave, CancellationToken ct)
    {
        var estado = await Dados.PrimeiroAsync(Dados.Consultar<ConversaDoCrm>().Where(l => l.Chave == chave), ct).ConfigureAwait(false);
        if (estado is null)
        {
            estado = ConversaDoCrm.Nova(chave, DateTimeOffset.UnixEpoch, Autor.Nome);
            Dados.Adicionar(estado);
        }

        return estado;
    }

    private static (string Texto, string Tom) SituacaoDa(IReadOnlyList<Linha> ordenadas, ConversaDoCrm? estado, bool encerrada)
    {
        if (encerrada) return ("Encerrada", "contorno");
        var ultima = ordenadas[^1];
        var resposta = ordenadas.LastOrDefault(l => l.DoPaciente)?.Resposta ?? RespostaDoPaciente.Nenhuma;
        return resposta switch
        {
            RespostaDoPaciente.Confirmou or RespostaDoPaciente.AceitouVaga when !ultima.DoPaciente || ultima.Resposta != RespostaDoPaciente.Nenhuma => ("Confirmado", "sucesso"),
            RespostaDoPaciente.PediuRemarcar when ultima.DoPaciente => ("Quer remarcar", "atencao"),
            RespostaDoPaciente.PediuCancelar when ultima.DoPaciente => ("Quer cancelar", "atencao"),
            RespostaDoPaciente.QuerAgendar when ultima.DoPaciente => ("Quer agendar", "info"),
            _ when !ultima.DoPaciente => ("Aguardando paciente", string.Empty),
            _ when estado?.ResponsavelNome is not null => ("Em atendimento", "info"),
            _ => ("Nova", "info"),
        };
    }

    private async Task<FichaDaConversa> FichaAsync(Contraparte contato, string? telefone, bool consentiu, CancellationToken ct)
    {
        var id = contato.Id;
        var paciente = await Dados.PrimeiroAsync(Dados.Ler<Paciente>().Where(p => p.Id == id), ct).ConfigureAwait(false);
        var carteirinha = await Dados.PrimeiroAsync(
            from c in Dados.Ler<CarteirinhaDoPaciente>()
            join cv in Dados.Ler<ConvenioDeFaturamento>() on c.ConvenioId equals cv.Id
            join op in Dados.Ler<Contraparte>() on cv.ContraparteId equals op.Id
            where c.PacienteId == id && c.Ativa
            orderby c.CriadaEm descending
            select new { op.Nome, c.Numero }, ct).ConfigureAwait(false);
        var agenda = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.PacienteId == id), ct).ConfigureAwait(false);
        var profissionais = agenda.Select(a => a.ProfissionalId).Distinct().ToList();
        var nomes = profissionais.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => profissionais.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct)
            .ConfigureAwait(false)).ToDictionary(p => p.Id, p => p.Nome);
        string Prof(Guid p) => nomes.GetValueOrDefault(p, "profissional");

        var atendidos = agenda.Where(a => a.Situacao == SituacaoDoAgendamento.Atendido).OrderBy(a => a.Data).ThenBy(a => a.Inicio).ToList();
        var ultimo = atendidos.LastOrDefault();
        var proximos = agenda.Where(a => a.Data >= Hoje && a.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado)
            .OrderBy(a => a.Data).ThenBy(a => a.Inicio).Take(3)
            .Select(a => new HorarioNaConversa(a.Id, a.Data, a.Inicio, Prof(a.ProfissionalId), TipoDe(a.Tipo),
                a.Situacao == SituacaoDoAgendamento.Confirmado ? "Confirmado" : "Marcado", true, a.Situacao == SituacaoDoAgendamento.Confirmado))
            .ToList();

        var pendentes = await Dados.ListarAsync(Dados.Ler<MensagemRecebidaDoWhatsApp>().Where(r => r.PacienteId == id && r.PedeAcao && r.ResolvidaEm == null)
            .OrderByDescending(r => r.RecebidaEm).Take(3), ct).ConfigureAwait(false);
        var resolver = new List<string>();
        resolver.AddRange(pendentes.Select(r => $"Responder: \"{Resumo(r.Texto ?? "mensagem sem texto")}\""));
        if (!consentiu) resolver.Add("Registrar o consentimento de WhatsApp (data e como autorizou)");
        if (telefone is null) resolver.Add("Cadastrar o celular");
        resolver.AddRange(proximos.Where(h => !h.Confirmado && h.Data <= Hoje.AddDays(2)).Select(h => $"Confirmar o horário de {h.Data.ToString("dd/MM", Br)} às {h.Inicio.ToString("HH:mm", Br)}"));

        return new FichaDaConversa(id, contato.Nome, paciente?.DataDeNascimento is { } n ? Paciente.Idade(n, Hoje) : null, paciente?.DataDeNascimento,
            TelefoneCelular.Mascarar(telefone), carteirinha?.Nome, Final(carteirinha?.Numero), Final(contato.Documento), consentiu,
            ultimo is null ? null : $"{TipoDe(ultimo.Tipo)} com {Prof(ultimo.ProfissionalId)}", ultimo?.Data, ultimo is null ? null : Hoje.DayNumber - ultimo.Data.DayNumber,
            atendidos.Count, resolver, proximos);
    }

    private static string TipoDe(TipoDeAgendamento t) => t switch { TipoDeAgendamento.Retorno => "Retorno", TipoDeAgendamento.Exame => "Exame", TipoDeAgendamento.Sessao => "Sessão", _ => "Consulta" };

    private static string? Final(string? numero)
    {
        var d = new string((numero ?? string.Empty).Where(char.IsDigit).ToArray());
        return d.Length < 4 ? null : d[^2..];
    }

    private static string Quando(DateTimeOffset q) => q.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM 'às' HH:mm", Br);

    // ───────────── Leitura: as três fontes, uma conversa ─────────────

    private static Guid? PacienteDaChave(string? chave) =>
        chave is not null && chave.StartsWith("p:", StringComparison.Ordinal) && Guid.TryParseExact(chave[2..], "N", out var id) ? id : null;

    private static string? TelefoneDaChave(string? chave) => chave is not null && chave.StartsWith("t:", StringComparison.Ordinal) ? chave[2..] : null;

    private static string ChaveDe(Guid? pacienteId, string? telefone) => pacienteId is { } p ? ChaveDoPaciente(p) : $"t:{telefone}";

    private async Task<List<Linha>> LinhasAsync(string? chave, CancellationToken ct)
    {
        var pacienteFiltro = PacienteDaChave(chave);
        var telefoneFiltro = TelefoneDaChave(chave);
        var linhas = new List<Linha>();
        var finalidades = (await Dados.ListarAsync(Dados.Ler<ModeloDeWhatsAppDoCrm>().Select(m => new { m.Id, m.Finalidade }), ct).ConfigureAwait(false))
            .ToDictionary(m => m.Id, m => m.Finalidade);

        var crm = Dados.Ler<EnvioDeWhatsAppDoCrm>();
        if (pacienteFiltro is { } pf) crm = crm.Where(e => e.PacienteId == pf);
        else if (telefoneFiltro is { } tf) crm = crm.Where(e => e.PacienteId == null && e.Para == tf);
        foreach (var e in await Dados.ListarAsync(crm.OrderByDescending(e => e.EnfileiradoEm).Take(500), ct).ConfigureAwait(false))
        {
            var origem = e.TextoLivre ? null : finalidades.TryGetValue(e.ModeloId, out var f) ? NomeHumano(f) : "Modelo da clínica";
            linhas.Add(new Linha(ChaveDe(e.PacienteId, e.Para), e.PacienteId, e.Para, false, e.Texto, e.EnfileiradoEm, SituacaoDe(e), e.Situacao == SituacaoDoEnvioDoCrm.Falhou,
                origem, e.Id));
        }

        // A confirmação e a oferta de vaga da agenda (módulo do WhatsApp): o texto não fica gravado; a linha diz o que foi.
        if (telefoneFiltro is null)
        {
            var agenda = Dados.Ler<MensagemDeWhatsApp>().Where(m => m.PacienteId != null);
            if (pacienteFiltro is { } pa) agenda = agenda.Where(m => m.PacienteId == pa);
            foreach (var m in await Dados.ListarAsync(agenda.OrderByDescending(m => m.CriadaEm).Take(500), ct).ConfigureAwait(false))
            {
                var horario = m.DataDoHorario is { } d && m.HoraDoHorario is { } h ? $" de {d.ToString("dd/MM", Br)} às {h.ToString("HH:mm", Br)}" : string.Empty;
                var texto = m.Finalidade switch
                {
                    FinalidadeDaMensagem.ConfirmacaoDeHorario => $"Pedido de confirmação do horário{horario}.",
                    FinalidadeDaMensagem.OfertaDeVaga => $"Oferta de horário{horario}.",
                    FinalidadeDaMensagem.ConviteDeRetencao => "Convite para marcar um horário.",
                    _ => "Mensagem da clínica.",
                };
                linhas.Add(new Linha(ChaveDoPaciente(m.PacienteId!.Value), m.PacienteId, null, false, texto, m.CriadaEm, MensagemDeWhatsApp.Rotulo(m.Situacao),
                    m.Situacao == SituacaoDaMensagem.Falhou, NomeHumano(m.Finalidade), m.Id,
                    DaAgenda: m.Finalidade is FinalidadeDaMensagem.ConfirmacaoDeHorario or FinalidadeDaMensagem.OfertaDeVaga));
            }
        }

        // As respostas do paciente (webhook). Número fora do cadastro vira conversa própria.
        var recebidas = Dados.Ler<MensagemRecebidaDoWhatsApp>();
        if (pacienteFiltro is { } pr) recebidas = recebidas.Where(r => r.PacienteId == pr);
        else if (telefoneFiltro is { } tr) recebidas = recebidas.Where(r => r.PacienteId == null && r.Telefone == tr);
        foreach (var r in await Dados.ListarAsync(recebidas.OrderByDescending(r => r.RecebidaEm).Take(500), ct).ConfigureAwait(false))
        {
            var numero = TelefoneCelular.Normalizar(r.Telefone) ?? r.Telefone;
            linhas.Add(new Linha(ChaveDe(r.PacienteId, numero), r.PacienteId, numero, true, string.IsNullOrWhiteSpace(r.Texto) ? "(mensagem sem texto)" : r.Texto!,
                r.RecebidaEm, null, false, null, r.Id, r.Interpretacao));
        }

        return linhas;
    }

    private async Task<Dictionary<Guid, string>> NomesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        ids.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(c => c.Id, c => c.Nome);

    private async Task<string> TelefoneDaConversaAsync(string chave, Guid? pacienteId, CancellationToken ct)
    {
        if (TelefoneDaChave(chave) is { } t) return t;
        var contato = pacienteId is { } id ? await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == id), ct).ConfigureAwait(false) : null;
        return TelefoneCelular.Normalizar(contato?.Telefone)
            ?? throw new RegraVioladaException("O paciente não tem celular no cadastro: cadastre para conversar pelo WhatsApp.", "telefone");
    }

    private static string SituacaoDe(EnvioDeWhatsAppDoCrm e) => e switch
    {
        { Incerto: true } => "Sem resposta da Meta",
        { Situacao: SituacaoDoEnvioDoCrm.Falhou } => "Não enviou",
        { Simulado: true } => "Simulada: nada saiu",
        { Situacao: SituacaoDoEnvioDoCrm.Enfileirado } => "Na fila",
        { Situacao: SituacaoDoEnvioDoCrm.Enviado } => "Enviada",
        { Situacao: SituacaoDoEnvioDoCrm.Entregue } => "Entregue",
        _ => "Lida",
    };

    private static string Resumo(string texto) => texto.Length <= 90 ? texto : texto[..90].TrimEnd() + "…";
}
