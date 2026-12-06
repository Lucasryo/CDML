using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Dmed;

/// <summary>O ano na tela: quanto o particular recebeu, de quantas pessoas, e o que falta para entrar no arquivo.</summary>
public sealed record ConferenciaDaDmed(int Ano, decimal Total, int Pacientes, decimal TotalNoArquivo, IReadOnlyList<PendenciaDaDmed> Pendencias)
{
    public bool Pronta => Pendencias.Count == 0;
}

public interface IServicoDaDmed
{
    /// <summary>Financeiro.Ver. Os recebimentos do particular no balcão do ano (sem os estornados), somados por paciente.</summary>
    Task<ConferenciaDaDmed> ConferirAsync(int ano, CancellationToken ct = default);

    /// <summary>
    /// Financeiro.Exportar. Gera o arquivo para o contador importar no PGD Dmed. Não transmite nada. Pagamento sem CPF de quem
    /// pagou fica de fora e volta como pendência (o arquivo sai mesmo assim: a tela avisa antes).
    /// </summary>
    Task<Resultado<ArquivoDaDmed>> GerarAsync(int ano, DeclaranteDaDmed declarante, CancellationToken ct = default);
}

/// <summary>
/// A Dmed do particular: o recebimento no balcão (RecebimentoNoBalcao, por paciente e data, sem estorno). Quem pagou é o paciente,
/// ou o responsável cadastrado na ficha (o menor ou dependente vira beneficiário). Convênio não entra: a operadora declara.
/// </summary>
public sealed class ServicoDaDmed(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio) : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDaDmed
{
    public async Task<ConferenciaDaDmed> ConferirAsync(int ano, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFinanceiro.Ver);
        var pagamentos = await PagamentosAsync(ano, ct).ConfigureAwait(false);
        var semDeclarante = Dominio.Financeiro.Dmed.Gerar(Math.Clamp(ano, Dominio.Financeiro.Dmed.PrimeiroAnoCalendario, Dominio.Financeiro.Dmed.AnoDeReferencia - 1),
            ParaConferir, pagamentos);
        return new ConferenciaDaDmed(ano, pagamentos.Sum(p => p.Valor), pagamentos.Count, semDeclarante.Total, semDeclarante.Pendencias);
    }

    public Task<Resultado<ArquivoDaDmed>> GerarAsync(int ano, DeclaranteDaDmed declarante, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Exportar, async () =>
        {
            var pagamentos = await PagamentosAsync(ano, ct).ConfigureAwait(false);
            var arquivo = Dominio.Financeiro.Dmed.Gerar(ano, declarante, pagamentos);
            Auditar("financeiro.dmed", "Dmed", Guid.Empty,
                $"Arquivo da Dmed {ano} gerado: {arquivo.Responsaveis} responsáveis, {arquivo.Beneficiarios} beneficiários, {arquivo.Pendencias.Count} pendências (não transmitido)");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return arquivo;
        }, ct);

    /// <summary>Um declarante fictício e válido só para a conferência (os pagamentos não dependem dele).</summary>
    private static readonly DeclaranteDaDmed ParaConferir = new("11222333000181", "Conferência", "52998224725", null, "52998224725", "Conferência", "11", "900000000", null);

    private async Task<List<PagamentoParticular>> PagamentosAsync(int ano, CancellationToken ct)
    {
        var de = new DateOnly(ano, 1, 1);
        var ate = new DateOnly(ano, 12, 31);
        // Todo dinheiro que entrou de paciente no ano: o balcão, a parcela do pacote e o recebimento em Contas a receber viram
        // movimento de recebimento ligado ao paciente; contar os movimentos (sem os estornados) conta cada real uma vez só.
        var recebidos = await Dados.ListarAsync(
            from m in Dados.Ler<Movimento>()
            join c in Dados.Ler<Contraparte>() on m.ContraparteId equals c.Id
            where m.Tipo == TipoDeMovimento.Recebimento && m.EstornadoPorId == null && m.EstornoDeId == null && m.Data >= de && m.Data <= ate && c.Tipo == TipoDeContraparte.Paciente
                && (m.Observacao == null || !m.Observacao.StartsWith(Movimento.ObservacaoDoAjusteDeForma))
            select new { PacienteId = c.Id, m.Valor, Desconto = 0m }, ct).ConfigureAwait(false);
        // v114 (revisão da Qualidade): o lançamento refeito pela troca de forma vale no ano em que o paciente PAGOU (a data do
        // comprovante), não no dia do ajuste.
        var refeitos = await Dados.ListarAsync(
            from r in Dados.Ler<CDML.Dominio.Recepcao.RecebimentoNoBalcao>().Where(r => r.Data >= de && r.Data <= ate).SelectMany(r => r.Partes)
            join m in Dados.Ler<Movimento>() on r.MovimentoId equals m.Id
            join c in Dados.Ler<Contraparte>() on m.ContraparteId equals c.Id
            where m.EstornadoPorId == null && c.Tipo == TipoDeContraparte.Paciente && m.Observacao != null && m.Observacao.StartsWith(Movimento.ObservacaoDoAjusteDeForma)
            select new { PacienteId = c.Id, m.Valor, Desconto = 0m }, ct).ConfigureAwait(false);
        recebidos = [.. recebidos, .. refeitos];
        var ids = recebidos.Select(r => r.PacienteId).Distinct().ToList();
        var pessoas = await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Nome, c.Documento }), ct).ConfigureAwait(false);
        var fichas = await Dados.ListarAsync(Dados.Ler<Paciente>().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.DataDeNascimento, p.ResponsavelNome, p.ResponsavelCpf }), ct).ConfigureAwait(false);
        return recebidos.GroupBy(r => r.PacienteId).Select(g =>
        {
            var c = pessoas.FirstOrDefault(x => x.Id == g.Key);
            var f = fichas.FirstOrDefault(x => x.Id == g.Key);
            var cpf = c?.Documento is { Length: 11 } d ? d : null;
            return new PagamentoParticular(g.Key, c?.Nome ?? "Paciente", cpf, f?.DataDeNascimento, f?.ResponsavelNome, f?.ResponsavelCpf, g.Sum(r => r.Valor - r.Desconto));
        }).ToList();
    }
}
