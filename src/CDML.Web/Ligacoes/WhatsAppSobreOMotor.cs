using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O WhatsApp das telas sobre <see cref="IServicoDoWhatsApp"/>: só tradução (o campo do motor vira o da tela).</summary>
public sealed class WhatsAppSobreOMotor(IServicoDoWhatsApp servico) : IWhatsAppNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["hora"] = "Hora", ["numero"] = "Numero", ["resolver"] = "Resolver",
    };

    public Task<EstadoDoWhatsApp> EstadoAsync(CancellationToken ct = default) => servico.EstadoAsync(ct);

    public async Task<ResultadoDaAcao> SalvarAsync(bool confirmacaoLigada, TimeOnly? hora, bool ofertaDeVagaLigada, CancellationToken ct = default)
    {
        if (Traducao.Faltando((hora is null, "Hora", "Escolha a hora do envio.")) is { } falta) return falta;
        return DaRecepcao.Traduzir(await servico.SalvarAsync(new DadosDoWhatsApp(confirmacaoLigada, hora, ofertaDeVagaLigada), ct),
            confirmacaoLigada ? $"Confirmação automática ligada: sai às {hora:HH\\:mm} do dia útil anterior." : "Configuração do WhatsApp salva.", Campos);
    }

    public async Task<ResultadoDoTesteDoWhatsApp> EnviarTesteAsync(string? numero, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(numero))
        {
            return new(false, null, "Digite o celular que vai receber o teste.", new Dictionary<string, string> { ["Numero"] = "Digite o celular que vai receber o teste." });
        }

        var r = await servico.EnviarTesteAsync(numero, ct);
        if (r.Sucesso) return new(true, r.Valor, r.Valor!.Frase, new Dictionary<string, string>());
        var erros = r.Campo is { } c && Campos.TryGetValue(c, out var campo)
            ? new Dictionary<string, string> { [campo] = r.Mensagem ?? "Confira." }
            : new Dictionary<string, string>();
        return new(false, null, r.Mensagem ?? "Nada foi tentado.", erros);
    }

    public Task<IReadOnlyList<MensagemDoPacienteNaTela>> MensagensDosPacientesAsync(CancellationToken ct = default) => servico.MensagensDosPacientesAsync(ct);

    public async Task<ResultadoDaAcao> ResolverAsync(Guid mensagemRecebidaId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.ResolverAsync(mensagemRecebidaId, ct), "Marcada como resolvida.", Campos, mensagemRecebidaId);

    public Task<ConfirmacoesDoDia> ConfirmacoesAsync(DateOnly data, CancellationToken ct = default) => servico.ConfirmacoesAsync(data, ct);

    public Task<IReadOnlyDictionary<Guid, SeloDoWhatsApp>> SelosAsync(IReadOnlyCollection<Guid> agendamentos, CancellationToken ct = default) =>
        servico.SelosAsync(agendamentos, ct);

    public Task<int> PendentesAsync(CancellationToken ct = default) => servico.PendentesAsync(ct);
}
