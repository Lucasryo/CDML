using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O WhatsApp das telas sobre <see cref="IServicoDoWhatsApp"/>: só tradução (o campo do motor vira o da tela).</summary>
public sealed class WhatsAppSobreOMotor(IServicoDoWhatsApp servico) : IWhatsAppNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["hora"] = "Hora", ["numero"] = "Numero", ["resolver"] = "Resolver", ["horasDeAntecedencia"] = "Antecedencia",
    };

    public Task<EstadoDoWhatsApp> EstadoAsync(CancellationToken ct = default) => servico.EstadoAsync(ct);

    public async Task<ResultadoDaAcao> RegistrarConsentimentoAsync(Guid pacienteId, string? origem, CancellationToken ct = default) =>
        Traducao.Acao(await servico.RegistrarConsentimentoAsync(pacienteId, origem, ct), "Consentimento registrado: o paciente pode receber pelo WhatsApp.");

    public async Task<ResultadoDaAcao> AvisarAgoraAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await servico.AvisarAgoraAsync(agendamentoId, ct);
        if (!r.Sucesso) return Traducao.Acao(r, string.Empty);
        var o = r.Valor!;
        return o.Desfecho is DesfechoDaOferta.Enviada or DesfechoDaOferta.SoEmArquivo ? ResultadoDaAcao.Feito(o.Frase) : ResultadoDaAcao.Recusado(o.Frase);
    }

    public async Task<ResultadoDaAcao> SalvarAsync(bool confirmacaoLigada, TimeOnly? hora, bool ofertaDeVagaLigada, int? horasDeAntecedencia, CancellationToken ct = default)
    {
        if (Traducao.Faltando((hora is null, "Hora", "Escolha a hora do envio.")) is { } falta) return falta;
        return DaRecepcao.Traduzir(await servico.SalvarAsync(new DadosDoWhatsApp(confirmacaoLigada, hora, ofertaDeVagaLigada, horasDeAntecedencia), ct),
            !confirmacaoLigada ? "Configuração do WhatsApp salva."
            : horasDeAntecedencia is { } h ? $"Confirmação automática ligada: sai {h} horas antes de cada consulta (das 7h às 20h)."
            : $"Confirmação automática ligada: sai às {hora:HH\\:mm} do dia útil anterior.", Campos);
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

    public Task<ListaFiltrada<MensagemDoPacienteNaTela>> MensagensDosPacientesAsync(FiltroDosPedidos filtro, CancellationToken ct = default) =>
        servico.MensagensDosPacientesAsync(filtro, ct);

    public async Task<ResultadoDaAcao> ResolverAsync(Guid mensagemRecebidaId, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.ResolverAsync(mensagemRecebidaId, ct), "Marcada como lida.", Campos, mensagemRecebidaId);

    public async Task<PedidoNaTela> ResolverPedidoAsync(Guid mensagemRecebidaId, DesfechoDoPedido desfecho, CancellationToken ct = default)
    {
        var r = await servico.ResolverPedidoAsync(mensagemRecebidaId, desfecho, ct);
        var feito = desfecho switch
        {
            DesfechoDoPedido.HorarioCancelado => "Horário cancelado: a vaga voltou para a agenda.",
            DesfechoDoPedido.HorarioRemarcado => "Pedido fechado: o horário já foi remarcado.",
            _ => "Pedido fechado: o horário continua marcado.",
        };
        return new PedidoNaTela(DaRecepcao.Traduzir(r, feito, Campos, mensagemRecebidaId), r.Sucesso ? r.Valor!.VagaAberta : null);
    }

    public Task<IReadOnlyDictionary<Guid, PedidoAbertoDoHorario>> PedidosAbertosAsync(IReadOnlyCollection<Guid> agendamentos, CancellationToken ct = default) =>
        servico.PedidosAbertosAsync(agendamentos, ct);

    public Task<ConfirmacoesDoDia> ConfirmacoesAsync(DateOnly data, CancellationToken ct = default) => servico.ConfirmacoesAsync(data, ct);

    public Task<ConfirmacoesDoDia> ConfirmacoesAsync(DateOnly data, FiltroDasConfirmacoes filtro, CancellationToken ct = default) => servico.ConfirmacoesAsync(data, filtro, ct);

    public Task<IReadOnlyDictionary<Guid, SeloDoWhatsApp>> SelosAsync(IReadOnlyCollection<Guid> agendamentos, CancellationToken ct = default) =>
        servico.SelosAsync(agendamentos, ct);

    public Task<int> PendentesAsync(CancellationToken ct = default) => servico.PendentesAsync(ct);
}
