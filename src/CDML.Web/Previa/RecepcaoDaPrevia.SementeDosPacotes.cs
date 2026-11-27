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
///   Pacote" (vende no check-in), cada um com uma Consulta particular hoje (ou, se a clínica não atende hoje, no próximo dia útil com
///   vaga), a partir das 10h, com a Dra. Teresa Aguiar (ou, no dia em que ela não atende, o Dr. Caio ou a Fga. Marina).
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public const string PacienteComPacote = "Paciente Fictícia do Pacote";
    public const string PacienteSemPacote = "Paciente Fictício sem Pacote";

    /// <summary>Com quem os dois do robô são marcados hoje: o primeiro desta lista que atende no dia (nunca a Dra. Lívia).</summary>
    private static readonly string[] ProfissionaisDosPacotes = ["Dra. Teresa Aguiar", "Dr. Caio Bittencourt", "Fga. Marina Albuquerque Sampaio"];

    /// <summary>Para o robô do cancelamento com devolução (dono, 25/11/2026): Fisioterapia paga inteira no PIX, 3 de 10 usadas.</summary>
    public const string PacienteDoCancelamento = "Paciente Fictícia do Cancelamento";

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

        // O do robô do cancelamento: vendido à vista, pago no PIX (a baixa de verdade no título), 3 de 10 usadas.
        var balcao = d.Ler<ConfiguracaoDoBalcao>().FirstOrDefault(c => c.Id == ConfiguracaoDoBalcao.IdUnico);
        var formaPix = d.Ler<FormaDePagamento>().FirstOrDefault(f => f.Tipo == TipoDeFormaDePagamento.Pix);
        if (balcao?.ContaDoPixId is { } contaPix && formaPix is not null)
        {
            var cancela = Contraparte.Criar(TipoDeContraparte.Paciente, PacienteDoCancelamento, Cpf("693314720"), agora);
            cancela.DefinirContato(null, "(00) 90000-0095", null);
            d.Por(cancela);
            d.Por(Paciente.Criar(cancela, new FichaInformada(null, new DateOnly(1979, 8, 21), SexoDoPaciente.NaoInformado, null, null, null, null, null, null), hoje, autor, agora));
            var id = Valor(servico.VenderAsync(new VendaDePacote(cancela.Id, fisioterapia)).GetAwaiter().GetResult(), "venda paga");
            var pacote = d.Ler<PacoteDoPaciente>().First(p => p.Id == id);
            var titulo = d.Ler<Titulo>().First(t => t.Id == pacote.TituloId);
            var parcela = titulo.Parcelas[0];
            d.Por(titulo.Baixar(new DadosDaBaixa(parcela.Id, contaPix, hoje, parcela.Valor, 0m, 0m, 0m, formaPix.Id, null, null, null, "Recebido na venda"), null, autor, agora));
            for (var i = 0; i < 3; i++) d.Por(pacote.Consumir(Guid.NewGuid(), hoje.AddDays(-7 * (3 - i)), i, hoje, autor, agora));
        }

        // Os dois do robô: uma Consulta particular no dia do pacote, cada um num horário livre a partir das 10h. A Dra. Teresa atende
        // só às segundas, quartas e sextas: nos outros dias úteis (CI v78, numa quinta) ela não tinha horário e os dois não eram marcados.
        // Fica com o primeiro que atende no dia: a Dra. Teresa, o Dr. Caio ou a Fga. Marina. Nunca a Dra. Lívia, a do "ver como
        // Profissional", que o robô do Chamar próximo chama (o paciente dele sairia da aba "A chegar").
        // O dia (lição 1 do CI, v86 no domingo 10h): hoje, se a clínica atende e há vaga; senão o próximo dia útil com vaga. Antes, num
        // dia sem atendimento, os dois nem eram criados e os robôs dos pacotes não achavam o paciente.
        var consulta = d.Ler<TipoDeAtendimentoDaAgenda>().FirstOrDefault(t => t.Nome == "Consulta");
        if (consulta is null) return;
        List<TimeOnly> LivresDe(ProfissionalDaClinica p, DateOnly dia) =>
            d.Ler<AgendaDoProfissional>().FirstOrDefault(a => a.Id == p.Id) is not { } ag ? []
            : ag.Horarios(dia)
                .Where(h => h.Inicio >= new TimeOnly(10, 0))
                .Where(h => !d.Ler<Agendamento>().Any(a => a.ProfissionalId == p.Id && a.Data == dia && a.Ocupa
                    && a.Inicio < h.Inicio.AddMinutes(consulta.DuracaoEmMinutos) && a.Fim > h.Inicio))
                .Select(h => h.Inicio).ToList();
        var candidatos = ProfissionaisDosPacotes
            .Select(nome => d.Ler<ProfissionalDaClinica>().FirstOrDefault(p => p.Nome == nome))
            .Where(p => p is not null).Select(p => p!).ToList();
        var (diaDoPacote, profissional, livres) = Enumerable.Range(0, 15).Select(hoje.AddDays)
            .Where(calendario.EhDiaUtil)
            .SelectMany(dia => candidatos.Select(p => (Dia: dia, Profissional: p, Livres: LivresDe(p, dia))))
            .FirstOrDefault(x => x.Livres.Count >= 2);
        if (profissional is null) return;
        var n = 0;
        foreach (var (nome, usadas) in new[] { (PacienteComPacote, 8), (PacienteSemPacote, -1) })
        {
            if (n >= livres.Count) break;
            var c = Contraparte.Criar(TipoDeContraparte.Paciente, nome, Cpf($"69{n}31469{n}5"[..9]), agora);
            c.DefinirContato(null, $"(00) 90000-00{90 + n}", null);
            d.Por(c);
            d.Por(Paciente.Criar(c, new FichaInformada(null, new DateOnly(1980 + n, 3, 12), SexoDoPaciente.NaoInformado, null, null, null, null, null, null), hoje, autor, agora));
            d.Por(Agendamento.Marcar(c.Id, profissional.Id, diaDoPacote, livres[n], consulta.DuracaoEmMinutos, consulta.Natureza, null, false, null, null, autor, agora, consulta.Id));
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
