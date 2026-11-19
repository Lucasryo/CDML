using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Recados, retornos e documentos das telas sobre <see cref="IServicoDasPendencias"/>: só tradução (o erro fica no nome do campo do motor).</summary>
public sealed class PendenciasSobreOMotor(IServicoDasPendencias servico) : IPendenciasNaTela
{
    /// <summary>O campo do erro na tela é o mesmo nome do motor (os formulários das pendências usam esses nomes).</summary>
    public static ResultadoDaAcao Traduzir(Resultado r, string feito, Guid? id = null)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.Sucesso) return ResultadoDaAcao.Feito(feito, id);
        var mensagem = r.Mensagem ?? "Nada foi gravado.";
        if (r.Erros.Count > 1)
        {
            // Todos os campos de uma vez (B39), com o nome de campo do motor, como a tela já espera.
            var campos = new Dictionary<string, string>();
            foreach (var e in r.Erros) campos.TryAdd(e.Campo, e.Frase);
            return ResultadoDaAcao.Recusado("Nada foi gravado. Corrija os campos marcados.", campos);
        }

        return r.Campo is null
            ? ResultadoDaAcao.Recusado(mensagem)
            : ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [r.Campo] = mensagem });
    }

    public Task<IReadOnlyList<RecadoNaTela>> RecadosAsync(bool soOsMeus, CancellationToken ct = default) => servico.RecadosAsync(soOsMeus, ct);

    public Task<ListaFiltrada<RecadoNaTela>> RecadosAsync(bool soOsMeus, FiltroDosRecados filtro, CancellationToken ct = default) => servico.RecadosAsync(soOsMeus, filtro, ct);

    public async Task<ResultadoDaAcao> AnotarRecadoAsync(DadosDoRecado dados, CancellationToken ct = default)
    {
        var r = await servico.AnotarRecadoAsync(dados, ct);
        return Traduzir(r, "Recado anotado.", r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> ResponderRecadoAsync(Guid recadoId, string? resposta, CancellationToken ct = default) =>
        Traduzir(await servico.ResponderRecadoAsync(recadoId, resposta, ct), "Resposta enviada à recepção.", recadoId);

    public async Task<ResultadoDaAcao> RegistrarRetornoDoRecadoAsync(Guid recadoId, MeioDeContato meio, bool falou, string? resumo, CancellationToken ct = default) =>
        Traduzir(await servico.RegistrarRetornoDoRecadoAsync(recadoId, meio, falou, resumo, ct), falou ? "Retorno registrado e recado resolvido." : "Tentativa registrada.", recadoId);

    public async Task<ResultadoDaAcao> ResolverRecadoAsync(Guid recadoId, string? desfecho, CancellationToken ct = default) =>
        Traduzir(await servico.ResolverRecadoAsync(recadoId, desfecho, ct), "Recado resolvido.", recadoId);

    public Task<IReadOnlyList<RetornoNaTela>> RetornosAsync(bool soOsMeus, CancellationToken ct = default) => servico.RetornosAsync(soOsMeus, ct);

    public async Task<ResultadoDaAcao> PedirRetornoAsync(PedidoDeRetorno pedido, CancellationToken ct = default)
    {
        var r = await servico.PedirRetornoAsync(pedido, ct);
        return Traduzir(r, "Pedido registrado: a recepção vai marcar.", r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> RegistrarContatoDoRetornoAsync(Guid retornoId, MeioDeContato meio, string? resumo, CancellationToken ct = default) =>
        Traduzir(await servico.RegistrarContatoDoRetornoAsync(retornoId, meio, resumo, ct), "Contato registrado.", retornoId);

    public async Task<ResultadoDaAcao> DispensarRetornoAsync(Guid retornoId, string? motivo, CancellationToken ct = default) =>
        Traduzir(await servico.DispensarRetornoAsync(retornoId, motivo, ct), "Retorno dispensado.", retornoId);

    public Task<IReadOnlyList<PrazoDeRetornoNaTela>> PrazosDeRetornoAsync(CancellationToken ct = default) => servico.PrazosDeRetornoAsync(ct);

    public async Task<ResultadoDaAcao> DefinirPrazoDeRetornoAsync(DadosDoPrazoDeRetorno dados, CancellationToken ct = default)
    {
        var r = await servico.DefinirPrazoDeRetornoAsync(dados, ct);
        return Traduzir(r, "Prazo de retorno salvo.", r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> DesativarPrazoDeRetornoAsync(Guid prazoId, CancellationToken ct = default) =>
        Traduzir(await servico.DesativarPrazoDeRetornoAsync(prazoId, ct), "Prazo desativado.", prazoId);

    public Task<IReadOnlyList<DocumentoNaTela>> DocumentosAsync(bool soOsMeus, CancellationToken ct = default) => servico.DocumentosAsync(soOsMeus, ct);

    public async Task<ResultadoDaAcao> ProtocolarDocumentoAsync(DadosDoDocumento dados, CancellationToken ct = default)
    {
        var r = await servico.ProtocolarDocumentoAsync(dados, ct);
        return r.Sucesso ? ResultadoDaAcao.Feito($"Protocolo {r.Valor!.Protocolo}", r.Valor.DocumentoId) : Traduzir(r, string.Empty);
    }

    public async Task<ResultadoDaAcao> DocumentoNaClinicaAsync(Guid documentoId, CancellationToken ct = default) =>
        Traduzir(await servico.DocumentoNaClinicaAsync(documentoId, ct), "Documento na clínica.", documentoId);

    public async Task<ResultadoDaAcao> AvisarDocumentoAsync(Guid documentoId, MeioDeContato meio, CancellationToken ct = default) =>
        Traduzir(await servico.AvisarDocumentoAsync(documentoId, meio, ct), "Aviso registrado.", documentoId);

    public async Task<ResultadoDaAcao> EntregarDocumentoAsync(Guid documentoId, DadosDaEntrega dados, CancellationToken ct = default) =>
        Traduzir(await servico.EntregarDocumentoAsync(documentoId, dados, ct), "Entrega registrada.", documentoId);

    public async Task<ResultadoDaAcao> CancelarDocumentoAsync(Guid documentoId, string? motivo, CancellationToken ct = default) =>
        Traduzir(await servico.CancelarDocumentoAsync(documentoId, motivo, ct), "Documento cancelado.", documentoId);

    public Task<AvisosDasPendencias> AvisosAsync(CancellationToken ct = default) => servico.AvisosAsync(ct);

    public Task<PendenciasDoPaciente> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default) => servico.DoPacienteAsync(pacienteId, ct);

    public Task<IReadOnlyList<ProfissionalDestinatario>> ProfissionaisAsync(CancellationToken ct = default) => servico.ProfissionaisAsync(ct);

    public Task<IReadOnlyList<PacienteDoProfissional>> MeusPacientesAsync(CancellationToken ct = default) => servico.MeusPacientesAsync(ct);
}
