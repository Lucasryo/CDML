using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using Contraparte = CDML.Dominio.Cadastros.Contraparte;

namespace CDML.Web.Previa;

/// <summary>
/// v112, só para os robôs de tela (<c>Previa__ReservadosDosRobos=true</c>, ligado pelo servidor dos robôs do roteiro): a prévia é
/// uma só para todos os robôs do job, e na v111 eles brigaram pelos mesmos pacientes e dependiam da hora (lição 65 do CI). Cada
/// robô que GRAVA na Recepção do dia ganha aqui um paciente fictício de nome fixo, com horário de hoje que já passou seja qual
/// for a hora em que a prévia sobe (uma hora e pouco atrás, preso ao dia). Sem a chave nada é semeado: as contagens da prévia,
/// dos testes de tela e da prova de carga não mudam.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    /// <summary>O pedaço comum dos nomes reservados: os outros robôs tiram essas linhas da escolha por ele.</summary>
    public const string MarcaDosReservados = "Reservad";

    /// <summary>Os pacientes reservados, na ordem dos horários (do mais antigo ao mais novo). Um por robô que grava.</summary>
    public static readonly IReadOnlyList<string> ReservadosDosRobos =
    [
        "Zélia Reservada Fictícia",   // DesfazerFaltaTests (registra a falta e desfaz)
        "Zeca Reservado Fictício",    // CorrecoesDoGerenteTests, computador (fica atendido)
        "Zilda Reservada Fictícia",   // CorrecoesDoGerenteTests, notebook e celular (abre e fecha sem gravar)
        "Zuleica Reservada Fictícia", // TrocarFormaDoAtendimentoTests (troca a forma e volta ao particular)
        "Zoraide Reservada Fictícia", // VaiPorDaV114Tests, computador (troca a forma na chegada e volta)
        "Zenon Reservado Fictício",   // VaiPorDaV114Tests, notebook
        "Zulmira Reservada Fictícia", // VaiPorDaV114Tests, celular
        "Zacarias Reservado Fictício", // VaiPorDaV114Tests, monitor largo
        "Zuriel Reservado Fictício",  // TrocaComPagoTests, computador (recebe e troca)
        "Zaira Reservada Fictícia",   // TrocaComPagoTests, celular (recebe e troca)
        "Zózimo Reservado Fictício",  // PagamentosDoBalcaoV117Tests: recebe dividido em 3 formas e confere o recibo
        "Zoé Reservada Fictícia",     // PagamentosDoBalcaoV117Tests: a recepção pede a devolução e o gerente devolve parte
        "Zuleide Reservada Fictícia", // PagamentosDoBalcaoV117Tests: devolver no crédito mais do que entrou no crédito
    ];

    private static void SemearReservadosDosRobos(DadosEmMemoria d, DateOnly hoje, DateTimeOffset agoraReal)
    {
        var autor = new Autor(null, "Joana Matos");
        // v113: cadastrados ONTEM, para não virarem "o primeiro paciente" das listas que ordenam pelo mais recente.
        var semeadoEm = new DateTimeOffset(hoje.AddDays(-1).ToDateTime(new TimeOnly(7, 30)), Brasilia);
        var profissional = d.Ler<ProfissionalDaClinica>().First(p => p.Nome == "Psic. Rafael Queiroz");
        var inicioDeHoje = new DateTimeOffset(hoje.ToDateTime(TimeOnly.MinValue), agoraReal.Offset);
        for (var i = 0; i < ReservadosDosRobos.Count; i++)
        {
            var c = Contraparte.Criar(TipoDeContraparte.Paciente, ReservadosDosRobos[i], null, semeadoEm);
            c.DefinirContato(null, $"(00) 97777-{6001 + i:D4}", null);
            d.Por(c);
            d.Por(Paciente.Criar(c, new FichaInformada(null, new DateOnly(1980 + i, 2, 10 + i), SexoDoPaciente.NaoInformado, null, null, null, null, null, null), hoje.AddDays(-1), autor, semeadoEm));
            // Sempre já passado: de dez em dez minutos, o último 20 minutos atrás (v117: a conta parte do fim, para caber reservado
            // novo sem cair no futuro); de madrugada fica preso à meia-noite de hoje.
            var t = agoraReal.AddMinutes(-(20 + (10 * (ReservadosDosRobos.Count - 1 - i))));
            if (t < inicioDeHoje) t = inicioDeHoje;
            d.Por(Agendamento.Marcar(c.Id, profissional.Id, hoje, new TimeOnly(t.Hour, t.Minute / 10 * 10), 30, TipoDeAgendamento.Consulta, null, true, null, null, autor, semeadoEm));
        }
    }
}
