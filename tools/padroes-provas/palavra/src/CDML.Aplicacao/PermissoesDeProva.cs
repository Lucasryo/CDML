namespace Prova;

// Erro plantado (v95.1): o nome da permissão aparece em Acessos › Perfis.
public static class PermissoesDeProva
{
    [Permissao("Especialidades e exames", "configurar", Descricao = "Cadastrar as especialidades.")]
    public const string Configurar = "Cadastros.EspecialidadesEExames";
}
