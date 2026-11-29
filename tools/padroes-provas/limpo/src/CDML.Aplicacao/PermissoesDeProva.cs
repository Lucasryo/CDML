namespace Prova;

// O certo (v95.1): o nome da tela no lugar da palavra que saiu; a chave interna pode ficar.
public static class PermissoesDeProva
{
    [Permissao("Serviços e preços", "configurar os serviços", Descricao = "Cadastrar e alterar os tipos de atendimento e os exames.")]
    public const string Configurar = "Cadastros.EspecialidadesEExames";
}
