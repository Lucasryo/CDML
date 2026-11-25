using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using Contraparte = CDML.Dominio.Cadastros.Contraparte;

namespace CDML.Web.Previa;

/// <summary>
/// A semente dos pacotes de sessões na prévia (25/11/2026), PELO MOTOR: o catálogo e as vendas passam pelo ServicoDePacotes (com
/// título a receber de verdade), as sessões usadas pelo domínio. Tudo fictício:
/// - o catálogo (Fisioterapia 10, Retornos 4, Acupuntura 8);
/// - Beatriz Montenegro Vasconcelos com Fisioterapia em uso, 4 de 10 (a tela de Pacotes não abre vazia);
/// - para o robô do fluxo: "Paciente Fictícia do Pacote" com 8 de 10 (o aviso "restam 2" já aparece) e "Paciente Fictício sem
///   Pacote" (vende no check-in), cada um com uma Consulta particular hoje, com a Dra. Teresa Aguiar, a partir das 10h.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public const string PacienteComPacote = "Paciente Fictícia do Pacote";
    public const string PacienteSemPacote = "Paciente Fictício sem Pacote";

    private static void SemearPacotes(DadosEmMemoria d, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    {
        var hoje = relogio.Hoje;
        var agora = relogio.Agora;
        var autor = new Autor(null, "Semente da prévia");
        var servico = new ServicoDePacotes(d, new SementeDaPrevia(), relogio, calendario);

        Guid Catalogo(string nome, TipoDeAgendamento tipo, int sessoes, decimal preco, int validade) =>
            Valor(servico.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo(nome, tipo, null, sessoes, preco, validade)).GetAwaiter().GetResult(), nome);
        var fisioterapia = Catalogo("Fisioterapia · 10 sessões", TipoDeAgendamento.Consulta, 10, 900m, 180);
        Catalogo("Retornos · 4 sessões", TipoDeAgendamento.Retorno, 4, 520m, 120);
        Catalogo("Acupuntura · 8 sessões", TipoDeAgendamento.Consulta, 8, 640m, 120);

        void EmUso(Guid pacienteId, int usadas)
        {
            var id = Valor(servico.VenderAsync(new VendaDePacote(pacienteId, fisioterapia, 2)).GetAwaiter().GetResult(), "venda");
            var pacote = d.Ler<PacoteDoPaciente>().First(p => p.Id == id);
            for (var i = 0; i < usadas; i++)
            {
                d.Por(pacote.Consumir(Guid.NewGuid(), hoje.AddDays(-7 * (usadas - i)), i, hoje, autor, agora));
            }
        }

        var beatriz = d.Ler<Contraparte>().FirstOrDefault(c => c.Nome == "Beatriz Montenegro Vasconcelos");
        if (beatriz is not null) EmUso(beatriz.Id, 4);

        // Os dois do robô: uma Consulta particular hoje, cada um num horário livre da Dra. Teresa a partir das 10h.
        var teresa = d.Ler<ProfissionalDaClinica>().FirstOrDefault(p => p.Nome == "Dra. Teresa Aguiar");
        var consulta = d.Ler<TipoDeAtendimentoDaAgenda>().FirstOrDefault(t => t.Nome == "Consulta");
        var agenda = teresa is null ? null : d.Ler<AgendaDoProfissional>().FirstOrDefault(a => a.Id == teresa.Id);
        if (teresa is null || consulta is null || agenda is null || !calendario.EhDiaUtil(hoje)) return;
        var livres = agenda.Horarios(hoje)
            .Where(h => h.Inicio >= new TimeOnly(10, 0))
            .Where(h => !d.Ler<Agendamento>().Any(a => a.ProfissionalId == teresa.Id && a.Data == hoje && a.Ocupa
                && a.Inicio < h.Inicio.AddMinutes(consulta.DuracaoEmMinutos) && a.Fim > h.Inicio))
            .Select(h => h.Inicio).ToList();
        var n = 0;
        foreach (var (nome, usadas) in new[] { (PacienteComPacote, 8), (PacienteSemPacote, -1) })
        {
            if (n >= livres.Count) break;
            var c = Contraparte.Criar(TipoDeContraparte.Paciente, nome, Cpf($"69{n}31469{n}5"[..9]), agora);
            c.DefinirContato(null, $"(00) 90000-00{90 + n}", null);
            d.Por(c);
            d.Por(Paciente.Criar(c, new FichaInformada(null, new DateOnly(1980 + n, 3, 12), SexoDoPaciente.NaoInformado, null, null, null, null, null, null), hoje, autor, agora));
            d.Por(Agendamento.Marcar(c.Id, teresa.Id, hoje, livres[n], consulta.DuracaoEmMinutos, consulta.Natureza, null, false, null, null, autor, agora, consulta.Id));
            if (usadas >= 0) EmUso(c.Id, usadas);
            n++;
        }
    }

    private static Guid Valor(CDML.Aplicacao.Financeiro.Resultado<Guid> r, string o) =>
        r.Sucesso ? r.Valor : throw new InvalidOperationException($"Semente dos pacotes da prévia ({o}): {r.Mensagem}");

    /// <summary>Quem semeia: pode tudo, só dentro da semente (nunca é a pessoa logada).</summary>
    private sealed class SementeDaPrevia : IUsuarioAtual
    {
        public Guid? Id => null;
        public string Nome => "Semente da prévia";
        public bool Pode(string permissao) => true;
    }
}
