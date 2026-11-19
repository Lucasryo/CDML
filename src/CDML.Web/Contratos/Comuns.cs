namespace CDML.Web.Contratos;

/// <summary>
/// Resposta de uma ação que grava (registrar recebimento, lançar conta…). Nada pela metade: quando
/// <see cref="Ok"/> é falso, NADA foi gravado, e os erros dizem, campo a campo, o que fazer.
/// </summary>
/// <param name="Erros">Campo (nome da propriedade do comando) → frase em português de clínica.</param>
/// <param name="Id">O que a ação criou, quando a tela precisa dele depois (ex.: o movimento do recebimento, para desfazer).</param>
/// <param name="Valor">Quanto a ação somou, como o serviço gravou (a baixa, o recebimento, o suprimento): é o "+ R$" que a tela
/// mostra ao lado do total (D3). Nulo quando a ação não soma dinheiro.</param>
public sealed record ResultadoDaAcao(bool Ok, string Mensagem, IReadOnlyDictionary<string, string> Erros, Guid? Id = null, decimal? Valor = null)
{
    public static ResultadoDaAcao Feito(string mensagem, Guid? id = null, decimal? valor = null) => new(true, mensagem, new Dictionary<string, string>(), id, valor);

    public static ResultadoDaAcao Recusado(string mensagem, IReadOnlyDictionary<string, string>? erros = null)
        => new(false, mensagem, erros ?? new Dictionary<string, string>());

    public string? Erro(string campo) => Erros.TryGetValue(campo, out var e) ? e : null;

    /// <summary>
    /// A frase para um aviso, quando a tela não tem o campo do erro (ação de um botão, sem formulário): o erro do campo, que diz o
    /// que fazer ("Escolha a sala…"), em vez de "Nada foi gravado. Corrija o campo marcado." sem campo nenhum marcado (B46).
    /// </summary>
    public string FraseSemCampo => Erros.Count == 0 ? Mensagem : Erros.Values.First();
}

/// <summary>Um item do que pede ação hoje. O estado e o rótulo vêm prontos ("Atrasado", "Prazo 14/11").</summary>
/// <param name="Quantidade">Quantos itens a linha reúne: é o número grande da fila "Precisa de você".</param>
/// <param name="Titulo">O nome curto, sem a contagem; nulo quando a origem só tem a frase (a fila usa o <paramref name="Texto"/>).</param>
/// <param name="Apoio">A linha de apoio, pronta.</param>
public sealed record Pendencia(string Estado, string Rotulo, string Texto, decimal? Valor, string Acao, string Href,
    int Quantidade = 1, string? Titulo = null, string? Apoio = null);

/// <summary>Uma opção de cadastro para listas (conta financeira, categoria, centro de custo, contraparte).</summary>
public sealed record OpcaoDeCadastro(Guid Id, string Nome, string? Apoio = null);

/// <summary>Formas de pagamento e recebimento.</summary>
public enum FormaDePagamento
{
    Pix,
    Dinheiro,
    CartaoDeDebito,
    CartaoDeCredito,
    Transferencia,
    Boleto
}

/// <summary>Um arquivo para baixar (pacote do contador, exportação). A tela só entrega ao navegador.</summary>
public sealed record ArquivoGerado(string Nome, string TipoDeConteudo, byte[] Conteudo);
