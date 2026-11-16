using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O exame em parceria sobre o serviço do motor: só tradução (o campo do motor vira o da tela, e a frase do que foi feito).</summary>
public sealed class ExamesEmParceriaSobreOMotor(IServicoDosExamesEmParceria servico) : IExamesEmParceriaNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["paciente"] = "Paciente", ["exame"] = "Exame", ["convenio"] = "Convenio", ["data"] = "Data", ["carteirinha"] = "Carteirinha", ["numero"] = "Carteirinha",
        ["validade"] = "Validade", ["validadeDaSenha"] = "ValidadeDaSenha", ["senha"] = "Senha", ["prometido"] = "Prometido",
    };

    public Task<IReadOnlyList<PedidoEmParceriaNaTela>> ListarAsync(CancellationToken ct = default) => servico.ListarAsync(ct);

    public Task<PrevisaoDoPedidoEmParceria> PreverAsync(Guid pacienteId, Guid exameId, Guid convenioId, CancellationToken ct = default) =>
        servico.PreverAsync(pacienteId, exameId, convenioId, ct);

    public async Task<ResultadoDaAcao> PedirAsync(DadosDoPedidoEmParceria dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (Traducao.Faltando((dados.PacienteId is null, "Paciente", "Escolha o paciente."), (dados.ExameId is null, "Exame", "Escolha o exame."),
                (dados.ConvenioId is null, "Convenio", "Escolha o convênio parceiro que faz o exame."), (dados.DataDoExame is null, "Data", "Informe o dia do exame (vai na guia)."),
                (string.IsNullOrWhiteSpace(dados.NumeroDaCarteirinha), "Carteirinha", "Informe o número da carteirinha do convênio (vai na guia).")) is { } falta)
        {
            return falta;
        }

        var r = await servico.PedirAsync(dados, ct);
        if (!r.Sucesso) return DaRecepcao.Traduzir(r, string.Empty, Campos);
        var f = r.Valor!;
        var feito = $"Pedido registrado: rascunho da guia {f.NumeroDaGuia} no faturamento"
            + (f.AguardaAutorizacao ? ", aguardando a autorização do convênio" : string.Empty)
            + (f.ProtocoloDoResultado is { } p ? $". Resultado acompanhado no protocolo {p}" : string.Empty) + ".";
        return ResultadoDaAcao.Feito(feito, f.PedidoId);
    }
}
