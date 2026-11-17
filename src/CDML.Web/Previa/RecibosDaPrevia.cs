using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Previa;

/// <summary>
/// Recepção v8 na prévia (paciente faltoso e recibo anual do IR), com pacientes SÓ desta parte, para não mexer nos números das
/// outras telas: a Rosângela pagou consultas no balcão ao longo do ano (dois profissionais, um desconto); o Davi é menor e quem
/// paga é a mãe (pagador e beneficiário diferentes no recibo); o Edson faltou três vezes no ano (faltoso pela regra padrão) e uma
/// há 14 meses (fora da janela). A clínica fictícia ganha um CNPJ inventado (raiz 00.1xx). Tudo em memória; comprovantes com
/// números altos, para não cruzar com os do balcão de hoje.
/// </summary>
internal static class RecibosDaPrevia
{
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);

    /// <summary>O CNPJ fictício da clínica da prévia (dígitos verificadores certos, raiz 00.1xx).</summary>
    public const string CnpjDaPrevia = "00123456000149";

    public static void Semear(DadosEmMemoria d, DateOnly hoje)
    {
        DateTimeOffset Em(DateOnly dia, int h, int m) => new(dia.ToDateTime(new TimeOnly(h, m)), Brasilia);
        var autor = new Autor(null, "Joana Matos");
        var agora = Em(hoje, 7, 30);
        var profs = d.Ler<ProfissionalDaClinica>().ToDictionary(p => p.Nome);
        var livia = profs["Dra. Lívia Moraes"];
        var caio = profs["Dr. Caio Bittencourt"];
        var teresa = profs["Dra. Teresa Aguiar"];

        // O CNPJ da clínica no recibo (a configuração da prévia nasce sem documento).
        var config = d.Ler<ConfiguracaoDoFinanceiro>().First();
        config.DefinirRecebedor(config.ChavePix, config.NomeDoRecebedor, config.CidadeDoRecebedor, CnpjDaPrevia, config.EnderecoNoRecibo);

        Guid Paciente(string nome, string cpfNoveDigitos, DateOnly nascimento, string? responsavel = null, string? cpfDoResponsavel = null)
        {
            var c = d.Por(Contraparte.Criar(TipoDeContraparte.Paciente, nome, RecepcaoDaPrevia.Cpf(cpfNoveDigitos), agora));
            d.Por(CDML.Dominio.Recepcao.Paciente.Criar(c, new FichaInformada(null, nascimento, SexoDoPaciente.NaoInformado, null, responsavel,
                responsavel is null ? null : "Mãe", null, cpfDoResponsavel, null), hoje, autor, agora.AddYears(-1)));
            return c.Id;
        }

        var rosangela = Paciente("Rosângela Vilar Pacheco", "813402517", new DateOnly(1979, 4, 21));
        var davi = Paciente("Davi Quintela Barros", "813402606", new DateOnly(2016, 9, 3), "Lúcia Quintela Barros", RecepcaoDaPrevia.Cpf("813402690"));
        var edson = Paciente("Edson Tavares Quintela", "813402789", new DateOnly(1966, 1, 30));

        var numero = 900L;
        void Pago(Guid paciente, ProfissionalDaClinica p, int mesesAtras, int dia, string referente, decimal valor, decimal desconto = 0m, FormaNoBalcao forma = FormaNoBalcao.Pix)
        {
            var data = new DateOnly(hoje.Year, Math.Max(1, hoje.Month - mesesAtras), Math.Min(dia, 28));
            if (data >= hoje)
            {
                return;
            }

            var a = d.Por(Agendamento.Marcar(paciente, p.Id, data, new TimeOnly(9, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, autor, Em(data.AddDays(-7), 10, 0)));
            a.RegistrarChegada(data, autor, Em(data, 8, 50));
            a.MarcarAtendido(autor, Em(data, 9, 30));
            var pago = valor - desconto;
            var parte = new ParteConferida(forma, pago, pago, 0m, null, null, null, null);
            d.Por(RecebimentoNoBalcao.Registrar(++numero, a.Id, paciente, Guid.NewGuid(), Guid.NewGuid(), referente, valor, valor, desconto,
                desconto > 0 ? "Paciente da campanha de retorno" : null, [(parte, Guid.NewGuid())], Guid.NewGuid(), data, autor, Em(data, 9, 35)));
        }

        Pago(rosangela, livia, 9, 12, "Consulta em consultório (clínica geral)", 350m);
        Pago(rosangela, livia, 7, 3, "Retorno em até 30 dias", 150m);
        Pago(rosangela, caio, 5, 20, "Consulta em consultório", 280m, 30m);
        Pago(rosangela, teresa, 3, 8, "Consulta em consultório", 280m, 0m, FormaNoBalcao.CartaoDeDebito);
        Pago(rosangela, livia, 1, 15, "Consulta em consultório (clínica geral)", 350m);
        Pago(davi, livia, 6, 10, "Consulta em consultório (clínica geral)", 350m);
        Pago(davi, livia, 2, 22, "Retorno em até 30 dias", 150m, 0m, FormaNoBalcao.Dinheiro);

        void Falta(Guid paciente, ProfissionalDaClinica p, int diasAtras)
        {
            var dia = hoje.AddDays(-diasAtras);
            var a = d.Por(Agendamento.Marcar(paciente, p.Id, dia, new TimeOnly(10, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, autor, Em(dia.AddDays(-10), 10, 0)));
            a.RegistrarFalta(autor, Em(dia, 10, 40), dia.ToDateTime(new TimeOnly(23, 0)));
        }

        Falta(edson, livia, 40);
        Falta(edson, teresa, 95);
        Falta(edson, caio, 200);
        Falta(edson, livia, 430);

        // O Edson tem horário amanhã com a Dra. Lívia: a marca de faltoso aparece no agendamento e, no dia, na chegada.
        var amanha = hoje.AddDays(1);
        d.Por(Agendamento.Marcar(edson, livia.Id, amanha, new TimeOnly(16, 30), 30, TipoDeAgendamento.Consulta, null, false, null, null, autor, agora));
    }
}
