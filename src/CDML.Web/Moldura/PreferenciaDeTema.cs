namespace CDML.Web.Moldura;

/// <summary>
/// O tema escolhido pela pessoa (claro ou escuro de conforto). Nesta etapa fica num cookie do navegador
/// (por pessoa e por aparelho); quando a entrada guardar preferências no cadastro do usuário, o
/// valor passa a vir de lá e o cookie vira só o atalho para o primeiro desenho.
/// </summary>
public static class PreferenciaDeTema
{
    public const string Cookie = "cdml-tema";
}
