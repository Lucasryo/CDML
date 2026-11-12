using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// Cadastro de feriados locais. Incluir ou remover recarrega a leitura em memória do calendário.
/// Vencimentos já lançados não mudam sozinhos (o lançamento guardou o dia útil daquele momento); a
/// inadimplência e a previsão recalculam o vencimento efetivo com o calendário atual.
/// </summary>
public sealed class ServicoDeFeriadosLocais(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IFeriadosLocaisCadastrados leitura)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeFeriadosLocais
{
    public Task<Resultado<Guid>> IncluirAsync(DadosDoFeriadoLocal feriado, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(feriado);
            var existente = await Dados.PrimeiroAsync(Dados.Ler<FeriadoLocal>().Where(f => f.Data == feriado.Data).Select(f => f.Nome), ct).ConfigureAwait(false);
            if (existente is not null)
            {
                throw new RegraVioladaException($"{feriado.Data:dd/MM/yyyy} já está cadastrado como \"{existente}\".", "data");
            }

            var novo = FeriadoLocal.Criar(feriado.Data, feriado.Nome, feriado.Abrangencia, Autor, Agora);
            Dados.Adicionar(novo);
            Auditar("feriado.incluido", nameof(FeriadoLocal), novo.Id, $"Feriado local incluído: {novo.Data:dd/MM/yyyy} · {novo.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            await leitura.RecarregarAsync(ct).ConfigureAwait(false);
            return novo.Id;
        }, ct);

    public Task<Resultado> RemoverAsync(Guid id, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            var f = await ObterAsync(Dados.Ler<FeriadoLocal>().Where(x => x.Id == id), "Feriado não encontrado.", null, ct).ConfigureAwait(false);
            Dados.Remover(f);
            Auditar("feriado.removido", nameof(FeriadoLocal), f.Id, $"Feriado local removido: {f.Data:dd/MM/yyyy} · {f.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            await leitura.RecarregarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<ItemDeFeriadoLocal>> ListarAsync(int? ano = null, CancellationToken ct = default)
    {
        ExigirVer();
        var q = Dados.Ler<FeriadoLocal>();
        if (ano is { } a)
        {
            var inicio = new DateOnly(a, 1, 1);
            var fim = new DateOnly(a, 12, 31);
            q = q.Where(f => f.Data >= inicio && f.Data <= fim);
        }

        return await Dados.ListarAsync(q.OrderBy(f => f.Data).Select(f => new ItemDeFeriadoLocal(f.Id, f.Data, f.Nome, f.Abrangencia, f.CriadoPorNome, f.CriadoEm)), ct).ConfigureAwait(false);
    }
}
