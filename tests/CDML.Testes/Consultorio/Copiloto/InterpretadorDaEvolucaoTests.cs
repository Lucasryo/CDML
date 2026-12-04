using CDML.Aplicacao.Consultorio.Copiloto;
using FluentAssertions;

namespace CDML.Testes.Consultorio.Copiloto;

/// <summary>
/// v111, "Ações do que você escreveu": a tabela do interpretador. Cada linha é uma frase de evolução (fictícia) e o que o sistema
/// entende dela. As negativas, os relatos e os prazos incertos NÃO podem gerar ficha; "prescrevo" nunca gera. O item sai com a
/// grafia do médico.
/// </summary>
public class InterpretadorDaEvolucaoTests
{
    [Theory]
    [InlineData("Retorno em 30 dias.", 30)]
    [InlineData("retorna em 2 semanas", 14)]
    [InlineData("RETORNO EM TRINTA DIAS", 30)]
    [InlineData("Retorno em duas semanas para reavaliação.", 14)]
    [InlineData("Reavaliação em 1 mês", 30)]
    [InlineData("retorno: 15 dias", 15)]
    [InlineData("Retorno 7 dias", 7)]
    [InlineData("Retorno em 30d", 30)]
    [InlineData("retornar em quarenta e cinco dias", 45)]
    [InlineData("Retorno daqui a três meses", 90)]
    [InlineData("retorno com exames em 60 dias", 60)]
    [InlineData("Oriento dieta, retorno em seis meses.", 180)]
    [InlineData("Peço que retorne em 10 dias", 10)]
    [InlineData("Sem febre, retorno em 7 dias", 7)]
    [InlineData("Retorno em 1 ano", 365)]
    [InlineData("Revisão em uma semana", 7)]
    public void Retorno_com_prazo_escrito_vira_ficha_com_os_dias(string frase, int dias)
    {
        var i = InterpretadorDaEvolucao.Ler(frase).Should().ContainSingle(x => x.Tipo == TipoDeIntencao.Retorno).Subject;
        i.Dias.Should().Be(dias);
        i.Trecho.Should().Be(frase.Trim().TrimEnd('.'), "a ficha mostra a frase do médico, como ele escreveu");
    }

    [Theory]
    [InlineData("Solicito hemograma, TSH", "hemograma|TSH")]
    [InlineData("peço USG de abdome", "USG de abdome")]
    [InlineData("Solicito hemograma completo, glicemia de jejum e creatinina.", "hemograma completo|glicemia de jejum|creatinina")]
    [InlineData("SOLICITO RX DE TÓRAX", "RX DE TÓRAX")]
    [InlineData("Solicito exames: TSH, T4 livre", "TSH|T4 livre")]
    [InlineData("Solicito os seguintes exames: lipidograma + TGO/TGP", "lipidograma|TGO/TGP")]
    [InlineData("Peço USG de abdome e pelve", "USG de abdome e pelve")]
    [InlineData("Solicito ECG para avaliar palpitação", "ECG")]
    [InlineData("Sem queixas hoje, solicito hemoglobina glicada", "hemoglobina glicada")]
    [InlineData("Solicitamos ecocardiograma", "ecocardiograma")]
    [InlineData("Solicito hemograma e prescrevo dipirona 500mg de 6/6h", "hemograma")]
    [InlineData("Solicito hemograma, mantenho losartana 50mg", "hemograma")]
    [InlineData("Solicito hemograma, TSH e oriento dieta", "hemograma|TSH")]
    [InlineData("Solicito TSH se persistir a queixa", "TSH")]
    public void Pedido_de_exame_sai_com_os_itens_como_o_medico_escreveu(string frase, string itens)
    {
        var i = InterpretadorDaEvolucao.Ler(frase).Should().ContainSingle().Subject;
        i.Tipo.Should().Be(TipoDeIntencao.PedidoDeExame);
        i.Exames.Should().Equal(itens.Split('|'));
    }

    [Theory]
    [InlineData("Encaminho ao cardiologista", "Cardiologista")]
    [InlineData("encaminho à ortopedia para avaliação", "Ortopedia")]
    [InlineData("Encaminhamento para fisioterapia", "Fisioterapia")]
    [InlineData("ENCAMINHO PARA O NEUROLOGISTA", "NEUROLOGISTA")]
    [InlineData("Encaminho a paciente para avaliação com o endocrinologista.", "Endocrinologista")]
    [InlineData("Encaminho ao serviço de cirurgia vascular", "Cirurgia vascular")]
    [InlineData("Encaminho ao cardiologista no retorno", "Cardiologista")]
    [InlineData("Encaminho à ortopedia hoje", "Ortopedia")]
    public void Encaminhamento_sai_com_o_destino_escrito(string frase, string paraQuem)
    {
        var i = InterpretadorDaEvolucao.Ler(frase).Should().ContainSingle().Subject;
        i.Tipo.Should().Be(TipoDeIntencao.Encaminhamento);
        i.ParaQuem.Should().Be(paraQuem);
    }

    [Theory]
    [InlineData("Atestado de 3 dias", 3)]
    [InlineData("afastamento por 2 dias", 2)]
    [InlineData("Forneço atestado médico de um dia.", 1)]
    [InlineData("ATESTADO POR CINCO DIAS", 5)]
    [InlineData("Afasto por 1 semana", 7)]
    [InlineData("Dou 2 dias de atestado", 2)]
    [InlineData("Atestado: 4 dias", 4)]
    public void Atestado_com_os_dias_escritos_vira_ficha(string frase, int dias)
    {
        var i = InterpretadorDaEvolucao.Ler(frase).Should().ContainSingle().Subject;
        i.Tipo.Should().Be(TipoDeIntencao.Atestado);
        i.Dias.Should().Be(dias);
    }

    [Theory]
    // Negadas.
    [InlineData("Sem necessidade de retorno.")]
    [InlineData("Sem necessidade de retorno em 30 dias")]
    [InlineData("Não solicito exames")]
    [InlineData("Não solicito hemograma no momento")]
    [InlineData("Não precisa retornar em 7 dias")]
    [InlineData("Não há necessidade de atestado de 3 dias")]
    [InlineData("Dispenso atestado de 2 dias")]
    [InlineData("Sem indicação de afastamento por 5 dias")]
    [InlineData("Não encaminho ao cardiologista")]
    [InlineData("Sem necessidade de encaminhamento ao especialista")]
    [InlineData("Retorno em 30 dias não é necessário")]
    [InlineData("Paciente nega necessidade de atestado de 1 dia")]
    // Relato do que já aconteceu.
    [InlineData("Trouxe atestado de 3 dias de outro serviço")]
    [InlineData("Veio para retorno em 30 dias")]
    [InlineData("Paciente retorna após 2 semanas, com melhora")]
    [InlineData("Retorna com 30 dias de pós-operatório")]
    [InlineData("Faltou ao retorno de 15 dias")]
    [InlineData("Dor em volta do umbigo há 3 dias")]
    // Sem o dado, o sistema não completa.
    [InlineData("Retorno se piora")]
    [InlineData("Retornar se febre por 3 dias")]
    [InlineData("Retorno com exames")]
    [InlineData("Retorno em alguns dias")]
    [InlineData("Retorno em 30 a 60 dias")]
    [InlineData("Retorno em um mês e meio")]
    [InlineData("Retorno em 2 anos")]
    [InlineData("Atestado de comparecimento")]
    [InlineData("Afastamento de 2 a 3 dias")]
    [InlineData("Solicito exames")]
    [InlineData("Solicito que retorne se piorar")]
    [InlineData("Solicito avaliação da nutrição")]
    [InlineData("Encaminho para casa com orientações")]
    [InlineData("Paciente encaminhado pela UBS")]
    [InlineData("Foi encaminhado ao cardiologista")]
    [InlineData("Tem encaminhamento para cirurgia vascular")]
    [InlineData("Paciente retorna com 30 dias, assintomático")]
    [InlineData("Retorno com 30 dias. Refere melhora")]
    [InlineData("Paciente solicita atestado de 3 dias")]
    [InlineData("Pede atestado de 2 dias, não vejo indicação")]
    [InlineData("Está de atestado de 15 dias pelo INSS")]
    [InlineData("Em afastamento por 30 dias pelo INSS")]
    [InlineData("Atestado de 3 dias emitido no pronto-socorro")]
    [InlineData("Não acho que seja o caso de retorno em 30 dias")]
    [InlineData("Não vejo no momento nenhuma razão clínica para dar atestado de 3 dias")]
    [InlineData("Pode voltar ao trabalho em 7 dias")]
    [InlineData("Voltar a treinar em 15 dias")]
    [InlineData("Solicito internação")]
    [InlineData("Solicito fisioterapia")]
    [InlineData("Solicito sessões de fonoaudiologia")]
    [InlineData("Solicito prescrevo dipirona 500mg")]
    // Receita fica manual.
    [InlineData("Prescrevo dipirona 500 mg de 6/6 h por 3 dias")]
    [InlineData("Prescrevo amoxicilina por 7 dias")]
    [InlineData("Mantenho losartana 50 mg, 1 comprimido ao dia")]
    [InlineData("")]
    [InlineData("Paciente em bom estado geral, corado, hidratado.")]
    public void Negativa_relato_prazo_incerto_e_receita_nao_geram_ficha(string frase) =>
        InterpretadorDaEvolucao.Ler(frase).Should().BeEmpty();

    [Fact]
    public void Uma_evolucao_inteira_gera_cada_ficha_uma_vez_na_ordem_do_texto()
    {
        const string evolucao = """
            Paciente com cefaleia há 5 dias, sem febre. Nega náuseas.
            Prescrevo dipirona 500 mg se dor, por 3 dias.
            Solicito hemograma, TSH e glicemia de jejum.
            Encaminho ao neurologista. Atestado de 2 dias.
            Retorno em 30 dias com os exames. Retorno em trinta dias.
            Solicito TSH.
            """;
        var lidas = InterpretadorDaEvolucao.Ler(evolucao);
        lidas.Select(i => i.Tipo).Should().Equal(TipoDeIntencao.PedidoDeExame, TipoDeIntencao.Encaminhamento, TipoDeIntencao.Atestado, TipoDeIntencao.Retorno);
        lidas[0].Exames.Should().Equal("hemograma", "TSH", "glicemia de jejum");
        lidas[0].Trecho.Should().Be("Solicito hemograma, TSH e glicemia de jejum");
        lidas[1].ParaQuem.Should().Be("Neurologista");
        lidas[2].Dias.Should().Be(2);
        lidas[3].Dias.Should().Be(30);
    }

    [Fact]
    public void Na_mesma_frase_cabem_duas_intencoes()
    {
        var lidas = InterpretadorDaEvolucao.Ler("Encaminho ao cardiologista e solicito ECG, retorno em 15 dias");
        lidas.Select(i => i.Tipo).Should().BeEquivalentTo([TipoDeIntencao.Retorno, TipoDeIntencao.PedidoDeExame, TipoDeIntencao.Encaminhamento]);
        lidas.Single(i => i.Tipo == TipoDeIntencao.PedidoDeExame).Exames.Should().Equal("ECG");
        lidas.Single(i => i.Tipo == TipoDeIntencao.Encaminhamento).ParaQuem.Should().Be("Cardiologista");
    }

    [Fact]
    public void O_rotulo_e_a_chave_da_ficha_dizem_so_o_que_foi_lido()
    {
        InterpretadorDaEvolucao.Ler("retorno em 1 dia").Single().Rotulo.Should().Be("Retorno em 1 dia");
        InterpretadorDaEvolucao.Ler("solicito hemograma, TSH").Single().Rotulo.Should().Be("Pedir exames: hemograma, TSH");
        InterpretadorDaEvolucao.Ler("solicito hemograma, TSH, T4 livre, ferritina, ureia").Single().Rotulo.Should().Be("Pedir exames: hemograma, TSH, T4 livre e mais 2");
        InterpretadorDaEvolucao.Ler("Retorno em 3 meses").Single().Rotulo.Should().Be("Retorno em 90 dias (3 meses)");
        InterpretadorDaEvolucao.Ler("Afasto por uma semana").Single().Rotulo.Should().Be("Atestado de 7 dias (uma semana)");
        InterpretadorDaEvolucao.Ler("peço TSH").Single().Rotulo.Should().Be("Pedir exame: TSH");
        InterpretadorDaEvolucao.Ler("atestado de 3 dias").Single().Rotulo.Should().Be("Atestado de 3 dias");
        InterpretadorDaEvolucao.Ler("Retorno em 30 dias").Single().Chave.Should().Be(InterpretadorDaEvolucao.Ler("RETORNO EM TRINTA DIAS!").Single().Chave);
    }
}
