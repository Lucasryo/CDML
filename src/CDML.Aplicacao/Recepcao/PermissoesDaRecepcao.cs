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

    /// <summary>O profissional vê a própria agenda (só leitura).</summary>
    [Permissao("Minha agenda", "ver a própria agenda", PerfisDePartida = PerfilDePartida.Profissional | PerfilDePartida.Gerente,
        Descricao = "O profissional ligado a este usuário vê a própria agenda do dia e da semana, e quem já chegou. Só leitura.")]
    public const string VerPropriaAgenda = "Recepcao.VerPropriaAgenda";

    /// <summary>Chamar o paciente para a sala (o painel da sala de espera mostra). O profissional chama os próprios pacientes.</summary>
    [Permissao("Recepção do dia", "chamar", PerfisDePartida = Balcao | PerfilDePartida.Profissional,
        Descricao = "Chamar o paciente que chegou para a sala ou consultório; o painel da sala de espera mostra o primeiro nome e a sala. O profissional chama só os próprios pacientes.")]
    public const string Chamar = "Recepcao.Chamar";

    /// <summary>Abrir o painel de chamada da TV da sala de espera (só leitura).</summary>
    [Permissao("Painel de chamada", "ver o painel", PerfisDePartida = Balcao | PerfilDePartida.PainelDeChamada,
        Descricao = "Abrir o painel da TV da sala de espera: só o primeiro nome com a inicial do sobrenome e a sala de cada chamada. Nada mais.")]
    public const string VerPainel = "Recepcao.VerPainel";

    /// <summary>Mesclar dois cadastros da mesma pessoa (passa agendamentos, carteirinhas, títulos e guias para o que fica).</summary>
    [Permissao("Pacientes", "mesclar cadastros duplicados", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Juntar dois cadastros da mesma pessoa: agendamentos, carteirinhas, títulos e guias passam para o que fica, com trilha. O outro fica desativado.")]
    public const string MesclarPacientes = "Recepcao.MesclarPacientes";
}
