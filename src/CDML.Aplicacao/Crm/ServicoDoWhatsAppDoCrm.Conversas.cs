using System.Globalization;
using System.Text.Json;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Crm;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Crm;

/// <summary>
/// A caixa de conversas do CRM. Uma conversa é um paciente (ou um número fora do cadastro), e reúne o que já existe: a
/// confirmação da agenda (MensagemDeWhatsApp), os envios do CRM e as respostas do paciente pelo webhook. Nada é duplicado:
/// a conversa só lê. Responder passa pela fila do CRM com as regras da Meta: texto livre só nas 24 h desde a última mensagem do
/// paciente; fora disso, só modelo aprovado; sempre com o consentimento do paciente.
/// </summary>
public sealed partial class ServicoDoWhatsAppDoCrm
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>A janela de atendimento da Meta: texto livre só até 24 h depois da última mensagem do paciente.</summary>
    public static readonly TimeSpan JanelaDeAtendimento = TimeSpan.FromHours(24);

    private sealed record Linha(string Chave, Guid? PacienteId, string? Telefone, bool DoPaciente, string Texto, DateTimeOffset Quando, string? Situacao, bool Falhou,
        string? Origem, Guid Id);

    public static string ChaveDoPaciente(Guid pacienteId) => $"p:{pacienteId:N}";

    public async Task<IReadOnlyList<ConversaNaLista>> ConversasAsync(string? busca, bool soAbertas, CancellationToken ct = default)
    {
        Exigir(PermissoesDaRecepcao.Ver);
        var linhas = await LinhasAsync(null, ct).ConfigureAwait(false);
        var nomes = await NomesAsync(linhas.Where(l => l.PacienteId is not null).Select(l => l.PacienteId!.Value).Distinct().ToList(), ct).ConfigureAwait(false);
        var lidas = (await Dados.ListarAsync(Dados.Ler<LeituraDaConversaDoCrm>(), ct).ConfigureAwait(false)).ToDictionary(l => l.Chave, l => l.LidaAte);
        var lista = new List<ConversaNaLista>();
        foreach (var g in linhas.GroupBy(l => l.Chave))
        {
            var ordenadas = g.OrderBy(l => l.Quando).ToList();
            var ultima = ordenadas[^1];
            var pacienteId = ordenadas.Select(l => l.PacienteId).FirstOrDefault(p => p is not null);
            var telefone = ordenadas.Select(l => l.Telefone).FirstOrDefault(t => t is not null);
            var nome = pacienteId is { } p && nomes.TryGetValue(p, out var n) ? n : "Número fora do cadastro";
            var lidaAte = lidas.GetValueOrDefault(g.Key, DateTimeOffset.MinValue);
            var naoLidas = ordenadas.Count(l => l.DoPaciente && l.Quando > lidaAte);
            var aberta = ultima.DoPaciente;
            lista.Add(new ConversaNaLista(g.Key, pacienteId, nome, TelefoneCelular.Mascarar(telefone), Resumo(ultima.Texto), ultima.DoPaciente, ultima.Quando, naoLidas, aberta));
        }

        var termo = (busca ?? string.Empty).Trim();
        return lista
            .Where(c => !soAbertas || c.Aberta || c.NaoLidas > 0)
            .Where(c => termo.Length == 0 || c.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase) || c.TelefoneMascarado.EndsWith(termo, StringComparison.Ordinal))
            .OrderByDescending(c => c.NaoLidas > 0).ThenByDescending(c => c.Quando).ToList();
    }

    public async Task<ConversaAberta?> ConversaAsync(string chave, CancellationToken ct = default)
    {
        Exigir(PermissoesDaRecepcao.Ver);
        var linhas = (await LinhasAsync(chave, ct).ConfigureAwait(false)).OrderBy(l => l.Quando).ToList();
        var pacienteId = PacienteDaChave(chave) ?? linhas.Select(l => l.PacienteId).FirstOrDefault(p => p is not null);
        if (linhas.Count == 0 && pacienteId is null) return null;
        var contato = pacienteId is { } pid ? await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pid), ct).ConfigureAwait(false) : null;
        var telefone = linhas.Select(l => l.Telefone).FirstOrDefault(t => t is not null) ?? TelefoneCelular.Normalizar(contato?.Telefone);
        var ultimaDoPaciente = linhas.Where(l => l.DoPaciente).Select(l => (DateTimeOffset?)l.Quando).LastOrDefault();
        var janela = ultimaDoPaciente is { } u && u + JanelaDeAtendimento > Agora ? u + JanelaDeAtendimento : (DateTimeOffset?)null;
        var modelos = await ModelosSemPermissaoAsync(true, ct).ConfigureAwait(false);
        return new ConversaAberta(chave, pacienteId, contato?.Nome ?? "Número fora do cadastro", TelefoneCelular.Mascarar(telefone),
            linhas.Select(l => new MensagemNaConversa(l.Id, l.DoPaciente, l.Texto, l.Quando, l.Situacao, l.Falhou, l.Origem)).ToList(),
            janela, contato is { Consentimento: { WhatsApp: true, RegistradoEm: not null } }, !whatsApp.Real, modelos);
    }

    public Task<Resultado> MarcarLidaAsync(string chave, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Ver, async () =>
        {
            var c = (chave ?? string.Empty).Trim();
            if (c.Length is 0 or > LeituraDaConversaDoCrm.ChaveMaxima) throw new RegraVioladaException("Conversa não encontrada.", "conversa");
            // Lida até a mais nova que a pessoa viu: o horário da Meta pode vir um pouco à frente do relógio do servidor.
            var ultima = (await LinhasAsync(c, ct).ConfigureAwait(false)).Where(l => l.DoPaciente).Select(l => (DateTimeOffset?)l.Quando).Max();
            var ate = ultima is { } u && u > Agora ? u : Agora;
            var lida = await Dados.PrimeiroAsync(Dados.Consultar<LeituraDaConversaDoCrm>().Where(l => l.Chave == c), ct).ConfigureAwait(false);
            if (lida is null) Dados.Adicionar(LeituraDaConversaDoCrm.Nova(c, ate, Autor.Nome));
            else lida.Ler(ate, Autor.Nome);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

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

        var crm = Dados.Ler<EnvioDeWhatsAppDoCrm>();
        if (pacienteFiltro is { } pf) crm = crm.Where(e => e.PacienteId == pf);
        else if (telefoneFiltro is { } tf) crm = crm.Where(e => e.PacienteId == null && e.Para == tf);
        foreach (var e in await Dados.ListarAsync(crm.OrderByDescending(e => e.EnfileiradoEm).Take(500), ct).ConfigureAwait(false))
        {
            linhas.Add(new Linha(ChaveDe(e.PacienteId, e.Para), e.PacienteId, e.Para, false, e.Texto, e.EnfileiradoEm, SituacaoDe(e), e.Situacao == SituacaoDoEnvioDoCrm.Falhou,
                e.TextoLivre ? null : e.Modelo, e.Id));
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
                    m.Situacao == SituacaoDaMensagem.Falhou, m.Modelo, m.Id));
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
                r.RecebidaEm, null, false, null, r.Id));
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
