using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using Contraparte = CDML.Dominio.Cadastros.Contraparte;

namespace CDML.Web.Previa;

/// <summary>
/// Os exames em parceria na prévia: feitos via convênio, ligados a convênios fictícios (Convênio Fictício E, Vitalis, Convênio Fictício F — esta
/// exige autorização sempre), com código TUSS de exemplo (fictício) e dois pedidos já feitos (um aguardando a autorização). Um
/// exame fica sem convênio ligado, para a tela mostrar o "nenhum ligado". Os serviços são os do motor.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public IExamesEmParceriaNaTela ExamesEmParceria(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ExamesEmParceriaSobreOMotor(new ServicoDosExamesEmParceria(dados, usuario, relogio, _calendario));
    }

    private static void SemearParceria(DadosEmMemoria d, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        var nomes = d.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Convenio).ToDictionary(c => c.Id, c => c.Nome);
        var convenios = d.Ler<ConvenioDeFaturamento>().ToDictionary(c => nomes[c.ContraparteId]);
        var aurora = convenios["Convênio Fictício E"].Id;
        var vitalis = convenios["Vitalis"].Id;
        var costa = convenios["Convênio Fictício F"].Id;

        // Código TUSS fictício (8 algarismos, de exemplo) e os convênios parceiros de cada exame; a Psicomotricidade fica sem convênio.
        var n = 0;
        TipoDeAtendimentoDaAgenda Ligar(string nome, string? preparo, params Guid[] parceiros)
        {
            n++;
            var t = DoCatalogo(d, nome);
            t.Alterar(t.Nome, t.Natureza, t.DuracaoEmMinutos, t.Especialidade, $"9990{n:D4}", preparo ?? t.InstrucoesDePreparo, autor, agora, LocalDoAtendimento.EmParceria, parceiros);
            return t;
        }

        var mamografia = Ligar("Mamografia", "Não use desodorante nem talco no dia. Traga as mamografias anteriores.", aurora, vitalis);
        Ligar("Colonoscopia", "O preparo intestinal é passado pelo parceiro ao marcar o dia.", aurora);
        var orelhinha = Ligar("Teste da orelhinha", "Traga a caderneta da criança. O parceiro liga para confirmar o dia.", costa, aurora);
        Ligar("Teste da linguinha", null, costa);
        Ligar("Audiometria tonal e vocal", "Evite ambiente barulhento nas 14 horas antes do exame.", vitalis);
        Ligar("Avaliação de linguagem", null, vitalis);
        Ligar("Exame PAC (processamento auditivo central)", null, vitalis);
        Ligar("Fonoaudiologia (cabine acústica)", null, vitalis, aurora);

        // Dois pedidos já feitos: a guia nasce junto (rascunho no faturamento); o da Convênio Fictício F aguarda a autorização (sem senha).
        var carteirinhas = d.Ler<CarteirinhaDoPaciente>().Where(c => c.Ativa).ToList();
        var pacientes = d.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente).ToDictionary(c => c.Id, c => c.Nome);
        void Pedido(long numero, TipoDeAtendimentoDaAgenda exame, Guid convenio, int diasAtras, int diaDoExame)
        {
            var cart = carteirinhas.FirstOrDefault(c => c.ConvenioId == convenio);
            if (cart is null) return;
            var data = hoje.AddDays(diaDoExame);
            var guia = d.Por(Guia.Criar(numero, new DadosDaGuia(TipoDeGuia.SpSadt, convenio, cart.PacienteId, pacientes[cart.PacienteId], cart.Numero, cart.Validade, data,
                new ProfissionalDaGuia(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty), null, null, [(exame.CodigoDoProcedimento!, null, 1)], null, null,
                TipoDeAtendimento.Exame), autor, agora.AddDays(-diasAtras)));
            d.Por(PedidoDeExameEmParceria.Registrar(cart.PacienteId, exame, convenio, data, guia.Id, null, autor, agora.AddDays(-diasAtras)));
        }

        Pedido(900201, mamografia, aurora, 2, 5);
        Pedido(900202, orelhinha, costa, 1, 8);
    }
}
