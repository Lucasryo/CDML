namespace CDML.Web.Moldura;

/// <summary>
/// O menu do módulo (a segunda coluna da moldura) aberto ou recolhido (decisão do dono, 15/11/2026;
/// docs/decisoes/moldura-e-perfis.md). Como o tema: um cookie do navegador, lido já no primeiro desenho (App.razor põe
/// <c>data-menu</c> no &lt;html&gt;), para nada pular de aberto para recolhido. Sem escolha gravada, o CSS decide pela
/// largura: recolhido abaixo de 1152 px, aberto acima. Quando as preferências forem para o cadastro do usuário, o valor
/// passa a vir de lá e o cookie vira só o atalho do primeiro desenho.
/// </summary>
public static class PreferenciaDoMenu
{
    public const string Cookie = "cdml-menu";

    public const string Recolhido = "recolhido";

    public const string Aberto = "aberto";

    /// <summary>O atalho de teclado que abre e recolhe o menu, como o leitor de tela o anuncia (aria-keyshortcuts).</summary>
    public const string AtalhoAria = "Control+\\";

    /// <summary>O atalho como a tela o escreve.</summary>
    public const string AtalhoNaTela = "Ctrl \\";

    /// <summary>O valor do cookie, se for um dos dois conhecidos; nulo (deixa a largura decidir) para qualquer outro.</summary>
    public static string? Ler(string? valorDoCookie) => valorDoCookie is Recolhido or Aberto ? valorDoCookie : null;

    /// <summary>O rótulo do botão, que diz o que ele FAZ (o estado vai em aria-expanded).</summary>
    public static string Rotulo(bool recolhido) => recolhido ? "Abrir o menu" : "Recolher o menu";
}

/// <summary>
/// Os avisos da central já abertos nesta sessão do navegador (por circuito). Fica fora do componente porque o sino muda
/// de lugar (painel do menu ↔ trilho) quando o menu recolhe, e o aviso lido não pode voltar a parecer novo por isso.
/// </summary>
public sealed class LidosDaCentral
{
    private readonly HashSet<string> _lidos = new(StringComparer.Ordinal);

    public bool Contem(string chave) => _lidos.Contains(chave);

    public void Marcar(string chave) => _lidos.Add(chave);
}
