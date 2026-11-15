using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// As permissões da recepção. O catálogo de acessos as acha pelo atributo. Recepção e Gerente nascem com as do balcão; o
/// Profissional, só com a da própria agenda (decisão do dono, 15/11/2026). Nenhuma delas mostra dinheiro.
/// </summary>
public static class PermissoesDaRecepcao
{
    private const PerfilDePartida Balcao = PerfilDePartida.Recepcao | PerfilDePartida.Gerente;

    /// <summary>Ver a recepção do dia, a agenda e os pacientes.</summary>
    [Permissao("Recepção", "ver", PerfisDePartida = Balcao, Descricao = "Ver a fila do dia, a agenda de todos os profissionais e a ficha dos pacientes.")]
    public const string Ver = "Recepcao.Ver";

    /// <summary>Cadastrar e alterar paciente e carteirinha.</summary>
    [Permissao("Pacientes", "cadastrar e alterar", PerfisDePartida = Balcao, Descricao = "Cadastrar paciente, alterar a ficha e as carteirinhas do convênio.")]
    public const string CadastrarPaciente = "Recepcao.CadastrarPaciente";

    /// <summary>Marcar, remarcar, confirmar e cancelar (com motivo).</summary>
    [Permissao("Agenda", "marcar", PerfisDePartida = Balcao, Descricao = "Marcar, encaixar, remarcar, confirmar e cancelar horários (o cancelamento guarda o motivo).")]
    public const string Agendar = "Recepcao.Agendar";

    /// <summary>Registrar a chegada, o atendimento, a falta, e emitir a declaração de comparecimento.</summary>
    [Permissao("Recepção do dia", "registrar chegada", PerfisDePartida = Balcao,
        Descricao = "Registrar chegada, início do atendimento, atendido e falta, e emitir a declaração de comparecimento.")]
    public const string RegistrarChegada = "Recepcao.RegistrarChegada";

    /// <summary>A grade de cada profissional, os bloqueios e o usuário de cada profissional.</summary>
    [Permissao("Agenda", "configurar", PerfisDePartida = Balcao,
        Descricao = "Definir a grade de cada profissional (dias, horários, duração), bloquear horários e ligar o profissional ao usuário dele.")]
    public const string ConfigurarAgenda = "Recepcao.ConfigurarAgenda";

    /// <summary>Incluir na lista de espera, oferecer a vaga que combina e tirar da lista (com motivo).</summary>
    [Permissao("Lista de espera", "incluir e oferecer vaga", PerfisDePartida = Balcao,
        Descricao = "Incluir paciente na lista de espera, oferecer a vaga que combina (aceitou ou recusou) e tirar da lista com o motivo.")]
    public const string ListaDeEspera = "Recepcao.ListaDeEspera";

    /// <summary>O profissional vê a própria agenda (só leitura).</summary>
    [Permissao("Minha agenda", "ver a própria agenda", PerfisDePartida = PerfilDePartida.Profissional | PerfilDePartida.Gerente,
        Descricao = "O profissional ligado a este usuário vê a própria agenda do dia e da semana, e quem já chegou. Só leitura.")]
    public const string VerPropriaAgenda = "Recepcao.VerPropriaAgenda";
}
