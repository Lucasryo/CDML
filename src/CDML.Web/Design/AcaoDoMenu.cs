namespace CDML.Web.Design;

/// <summary>
/// Uma ação do menu da linha (MenuDaLinha). <paramref name="SemVolta"/> marca a ação que não se desfaz: ela aparece
/// separada, em vermelho, e o que ela faz é ABRIR a confirmação (Flutuante modal--dialogo ou Dialogos.ConfirmarAsync),
/// nunca agir direto do menu. Só entram ações que a tela já tem.
/// </summary>
public sealed record AcaoDoMenu(string Rotulo, Func<Task> Fazer, bool SemVolta = false, string? Chave = null);
