namespace CDML.Aplicacao.Financeiro;

/// <summary>Por que a operação não foi feita. A tela escolhe a cara do aviso por aqui.</summary>
public enum MotivoDaFalha
{
    /// <summary>Dado inválido ou regra de negócio: a mensagem diz o que corrigir, junto do <see cref="Resultado.Campo"/>.</summary>
    Regra = 1,

    /// <summary>O usuário não tem a permissão. Segunda barreira: a tela já devia ter escondido a ação.</summary>
    SemPermissao = 2,

    NaoEncontrado = 3,

    /// <summary>Data num mês fechado: a tela pode oferecer "lançar como ajuste num mês aberto".</summary>
    PeriodoFechado = 4,

    /// <summary>Alguém gravou antes (duplo clique, outra pessoa na mesma conta): recarregue e confira.</summary>
    Conflito = 5
}

/// <summary>Resposta de um caso de uso que grava. Nunca lança exceção para a tela por regra de negócio.</summary>
public class Resultado
{
    protected Resultado(bool sucesso, string? mensagem, string? campo, MotivoDaFalha? motivo)
    {
        Sucesso = sucesso;
        Mensagem = mensagem;
        Campo = campo;
        Motivo = motivo;
    }

    public bool Sucesso { get; }

    /// <summary>Na falha: a frase para a pessoa, em português de clínica, dizendo o que fazer.</summary>
    public string? Mensagem { get; }

    /// <summary>Na falha: o campo junto do qual mostrar a frase (nome do campo do formulário), quando houver.</summary>
    public string? Campo { get; }

    public MotivoDaFalha? Motivo { get; }

    /// <summary>Na falha de formulário: todos os campos recusados de uma vez (vazio quando a falha é uma só, em <see cref="Campo"/>).</summary>
    public IReadOnlyList<CDML.Dominio.Financeiro.ErroDeCampo> Erros { get; private init; } = [];

    public static Resultado Ok() => new(true, null, null, null);

    public static Resultado Falha(string mensagem, string? campo = null, MotivoDaFalha motivo = MotivoDaFalha.Regra) => new(false, mensagem, campo, motivo);

    public static Resultado<T> Ok<T>(T valor) => new(true, valor, null, null, null);

    public static Resultado<T> Falha<T>(string mensagem, string? campo = null, MotivoDaFalha motivo = MotivoDaFalha.Regra) => new(false, default, mensagem, campo, motivo);

    /// <summary>Falha com vários campos recusados de uma vez: a primeira frase continua em <see cref="Mensagem"/> e <see cref="Campo"/>.</summary>
    public static Resultado<T> Falha<T>(IReadOnlyList<CDML.Dominio.Financeiro.ErroDeCampo> erros)
    {
        ArgumentNullException.ThrowIfNull(erros);
        return new(false, default, erros[0].Frase, erros[0].Campo, MotivoDaFalha.Regra) { Erros = erros };
    }

    /// <summary>Repassa a falha de outro resultado com outro tipo de valor.</summary>
    public static Resultado<T> Falha<T>(Resultado falha)
    {
        ArgumentNullException.ThrowIfNull(falha);
        return new(false, default, falha.Mensagem, falha.Campo, falha.Motivo) { Erros = falha.Erros };
    }
}

/// <summary>Resultado com valor (o Id criado, o recibo gerado…).</summary>
public sealed class Resultado<T> : Resultado
{
    internal Resultado(bool sucesso, T? valor, string? mensagem, string? campo, MotivoDaFalha? motivo)
        : base(sucesso, mensagem, campo, motivo)
    {
        Valor = valor;
    }

    public T? Valor { get; }
}

/// <summary>Uma página de lista.</summary>
public sealed record Pagina<T>(IReadOnlyList<T> Itens, int Total, int NumeroDaPagina, int TamanhoDaPagina)
{
    public int TotalDePaginas => TamanhoDaPagina <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling(Total / (double)TamanhoDaPagina));
}

/// <summary>Item de lista de escolha (credor, categoria, conta…).</summary>
public sealed record OpcaoDeLista(Guid Id, string Rotulo, string? Detalhe = null);

/// <summary>Arquivo gerado para baixar (CSV, ZIP).</summary>
public sealed record ArquivoGerado(string NomeDoArquivo, string TipoDeConteudo, byte[] Conteudo);
