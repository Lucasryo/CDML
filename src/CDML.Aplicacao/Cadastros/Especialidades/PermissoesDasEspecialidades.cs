using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Cadastros.Especialidades;

/// <summary>
/// Quem configura o que a clínica atende: as especialidades, os tipos de atendimento (consultas, exames, sessões, coletas) e os
/// convênios de cada exame em parceria. "Gerência configura" (decisão do dono, 16/11/2026): de partida, só o Gerente (e o
/// Master, que tem todas). A recepção continua configurando a grade, os bloqueios, as salas e os limites da fila
/// (<see cref="Recepcao.PermissoesDaRecepcao.ConfigurarAgenda"/>); só as especialidades e os tipos saíram de lá
/// (docs/decisoes/especialidades-e-exames.md, seção 10).
/// </summary>
public static class PermissoesDasEspecialidades
{
    /// <summary>Cadastrar, alterar e desativar especialidades e tipos de atendimento, e carregar o catálogo inicial.</summary>
    [Permissao("Especialidades e exames", "configurar", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Cadastrar e alterar as especialidades e os tipos de atendimento (consultas, exames, sessões, coletas), ligar os convênios de cada exame em parceria e carregar o catálogo inicial.")]
    public const string Configurar = "Cadastros.EspecialidadesEExames";
}
