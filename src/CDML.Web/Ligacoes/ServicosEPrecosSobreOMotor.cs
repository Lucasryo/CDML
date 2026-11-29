using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Aplicacao.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Ligacoes;

/// <summary>v93 (dono): a tela Configuração › Serviços e preços. Lê o catálogo e grava pelo motor; a resposta vem pronta para a tela.</summary>
public interface IServicosEPrecosNaTela
{
    Task<CatalogoDeServicosNaTela> ListarAsync(FiltroDoCatalogo filtro, CancellationToken ct = default);

    Task<ServicoNaTela?> AbrirAsync(ChaveDoServico chave, CancellationToken ct = default);

    /// <summary>Ok: o <c>Id</c> é o da linha criada (tipo de atendimento ou pacote).</summary>
    Task<ResultadoDaAcao> CriarAsync(NovoServico novo, CancellationToken ct = default);

    Task<ResultadoDaAcao> AlterarAsync(ChaveDoServico chave, DadosDoServico dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> DefinirPrecoAsync(DefinicaoDePreco preco, CancellationToken ct = default);

    Task<ResultadoDaAcao> AtivarAsync(ChaveDoServico chave, bool ativo, CancellationToken ct = default);

    /// <summary>v95.1: o uso do serviço (nulo: não existe), para a frase do Excluir ou do Remover.</summary>
    Task<UsoDoServico?> UsoAsync(ChaveDoServico chave, CancellationToken ct = default);

    /// <summary>v95.1: apaga o serviço nunca usado.</summary>
    Task<ResultadoDaAcao> ExcluirAsync(ChaveDoServico chave, string nome, CancellationToken ct = default);

    /// <summary>v95.1 "Remover preço": nunca cobrado, exclui; cobrado, vale até ontem e fica no histórico. A mensagem diz qual.</summary>
    Task<ResultadoDaAcao> RemoverPrecoAsync(Guid precoId, CancellationToken ct = default);
}

/// <summary>A ligação: só tradução (o campo do motor é o mesmo da tela) e a frase do que foi feito.</summary>
public sealed class ServicosEPrecosSobreOMotor(IServicosEPrecos servico) : IServicosEPrecosNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new[]
    {
        "tipo", "nome", "duracao", "preco", "desde", "sessoes", "validade", "sessaoDoPacote",
        "codigo", "preparo", "profissional", "regiaoDoCorpo", "medidaDaSerie", "unidadeDaSerie", "pacote", "valor", "convenio",
    }.ToDictionary(c => c, c => c);

    public Task<CatalogoDeServicosNaTela> ListarAsync(FiltroDoCatalogo filtro, CancellationToken ct = default) => servico.ListarAsync(filtro, ct);

    public Task<ServicoNaTela?> AbrirAsync(ChaveDoServico chave, CancellationToken ct = default) => servico.AbrirAsync(chave, ct);

    public async Task<ResultadoDaAcao> CriarAsync(NovoServico novo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(novo);
        var r = await servico.CriarAsync(novo, ct);
        var nome = novo.Nome?.Trim();
        var feito = $"{nome} incluído em Serviços e preços.";
        return DaRecepcao.Traduzir(r, feito, Campos, r.Sucesso ? r.Valor!.Id : null);
    }

    public async Task<ResultadoDaAcao> AlterarAsync(ChaveDoServico chave, DadosDoServico dados, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.AlterarAsync(chave, dados, ct), "Serviço salvo.", Campos, chave.Id);

    public async Task<ResultadoDaAcao> DefinirPrecoAsync(DefinicaoDePreco preco, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(preco);
        var feito = preco.Valor is { } v ? $"Preço salvo: {Formato.Dinheiro(v)}, vale desde {Formato.Data(preco.Desde ?? DateOnly.FromDateTime(DateTime.Today))}." : "Preço tirado: a célula fica sem preço.";
        return DaRecepcao.Traduzir(await servico.DefinirPrecoAsync(preco, ct), feito, Campos, preco.Servico.Id);
    }

    public async Task<ResultadoDaAcao> AtivarAsync(ChaveDoServico chave, bool ativo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(chave);
        Resultado r = ativo ? await servico.ReativarAsync(chave, ct) : await servico.DesativarAsync(chave, ct);
        var feito = ativo ? "Serviço reativado." : chave.Tipo == TipoDeServico.Pacote
            ? "Pacote fora do catálogo: não se vende mais; quem comprou continua usando."
            : "Serviço desativado: sai da escolha ao marcar; o que já foi marcado continua.";
        return DaRecepcao.Traduzir(r, feito, Campos, chave.Id);
    }

    public Task<UsoDoServico?> UsoAsync(ChaveDoServico chave, CancellationToken ct = default) => servico.UsoAsync(chave, ct);

    public async Task<ResultadoDaAcao> ExcluirAsync(ChaveDoServico chave, string nome, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(chave);
        return DaRecepcao.Traduzir(await servico.ExcluirAsync(chave, ct), $"{nome} excluído.", Campos, chave.Id);
    }

    public async Task<ResultadoDaAcao> RemoverPrecoAsync(Guid precoId, CancellationToken ct = default)
    {
        var r = await servico.RemoverPrecoAsync(precoId, ct);
        var ontem = DateOnly.FromDateTime(DateTime.Today).AddDays(-1);
        var feito = r.Sucesso && r.Valor ? "Preço excluído." : $"Preço removido: valeu até {Formato.Data(ontem)} e fica no histórico.";
        return DaRecepcao.Traduzir(r, feito, Campos, precoId);
    }
}
