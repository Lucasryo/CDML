using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>As regras do consultório no domínio, sem banco (dados fictícios). Hoje é quinta, 12/11/2026.</summary>
public class RegrasDoConsultorioTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Autor Dra = new(Guid.NewGuid(), "Dra. Exemplo Consultório");

    private static Agendamento Chegou()
    {
        var a = Agendamento.Marcar(Guid.NewGuid(), Guid.NewGuid(), Hoje, new TimeOnly(10, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, Dra, Agora);
        a.RegistrarChegada(Hoje, Dra, Agora);
        return a;
    }

    private static AtendimentoClinico Aberto() => AtendimentoClinico.Abrir(Chegou(), Hoje, Dra, Agora);

    [Theory]
    [InlineData("j06.9", "J06.9")]
    [InlineData("J069", "J06.9")]
    [InlineData(" I10 ", "I10")]
    [InlineData("", null)]
    public void Cid_se_normaliza(string informado, string? esperado) => RegrasDoConsultorio.Cid(informado).Should().Be(esperado);

    [Theory]
    [InlineData("06.9")]
    [InlineData("JJ6")]
    [InlineData("J06.")]
    public void Cid_invalido_diz_o_formato(string informado)
    {
        var ato = () => RegrasDoConsultorio.Cid(informado);
        ato.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "cid" && e.Message.Contains("J06.9"));
    }

    [Fact]
    public void Atendimento_so_nasce_de_quem_chegou_hoje()
    {
        var marcado = Agendamento.Marcar(Guid.NewGuid(), Guid.NewGuid(), Hoje, new TimeOnly(10, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, Dra, Agora);
        var ato = () => AtendimentoClinico.Abrir(marcado, Hoje, Dra, Agora);
        ato.Should().Throw<RegraVioladaException>().WithMessage("O paciente ainda não chegou*");

        var outroDia = () => AtendimentoClinico.Abrir(Chegou(), Hoje.AddDays(1), Dra, Agora);
        outroDia.Should().Throw<RegraVioladaException>().WithMessage("Só se atende quem está na fila de hoje.");
    }

    [Fact]
    public void Sinais_fora_da_faixa_e_pressao_invertida_sao_recusados_com_o_campo()
    {
        var at = Aberto();
        var febre = () => at.RegistrarEvolucao(null, null, SinaisInformados.Nenhum with { Temperatura = 52m }, "Texto", null, Agora);
        febre.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "temperatura");
        var invertida = () => at.RegistrarEvolucao(null, null, SinaisInformados.Nenhum with { PressaoSistolica = 80, PressaoDiastolica = 120 }, "Texto", null, Agora);
        invertida.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "pressaoDiastolica");
        at.Evolucao.Should().BeNull("nada da evolução recusada foi gravado");
    }

    [Fact]
    public void Finalizar_pede_a_evolucao_e_depois_a_evolucao_nao_muda_so_ganha_adendo()
    {
        var at = Aberto();
        var semTexto = () => at.Finalizar(Dra, Agora);
        semTexto.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "evolucao");

        var adendoCedo = () => AdendoDaEvolucao.Registrar(at, "Corrigir", Dra, Agora);
        adendoCedo.Should().Throw<RegraVioladaException>().WithMessage("*corrija a própria evolução*");

        at.RegistrarEvolucao("Dor de garganta", null, new SinaisInformados(120, 80, 72, 37.8m, 98, 70.5m, 170), "Orofaringe hiperemiada. Conduta sintomática.", "J02.9", Agora);
        at.Situacao.Should().Be(SituacaoDoAtendimentoClinico.EmAtendimento);
        at.Finalizar(Dra, Agora.AddMinutes(20));
        (at.Situacao, at.FinalizadoEm, at.FinalizadoPorNome).Should().Be((SituacaoDoAtendimentoClinico.Finalizado, Agora.AddMinutes(20), Dra.Nome));

        var mudar = () => at.RegistrarEvolucao("Outra", null, SinaisInformados.Nenhum, "Outra", null, Agora);
        mudar.Should().Throw<RegraVioladaException>().WithMessage("*Acrescente um adendo.");
        var deNovo = () => at.Finalizar(Dra, Agora);
        deNovo.Should().Throw<RegraVioladaException>().WithMessage("Este atendimento já foi finalizado.");

        var adendo = AdendoDaEvolucao.Registrar(at, "  Retorno em 7 dias se persistir.  ", Dra, Agora.AddHours(1));
        (adendo.Texto, adendo.AutorNome, adendo.Em).Should().Be(("Retorno em 7 dias se persistir.", Dra.Nome, Agora.AddHours(1)));
        at.Evolucao.Should().Be("Orofaringe hiperemiada. Conduta sintomática.", "o adendo não reescreve a evolução");
    }

    [Fact]
    public void C37_a_confirmacao_e_o_atestado_dizem_o_mesmo_sobre_o_cid()
    {
        // CID escrito sem a autorização: a confirmação diz que sai sem ele, e o que vai ao motor também vai sem (emite).
        Atestado.CidQueVai("m54.5 ", false).Should().BeNull();
        Atestado.FraseDoCid("m54.5 ", false).Should().Be("sem o CID M54.5 (o paciente não autorizou)");
        var at = Aberto();
        Atestado.Emitir(at, Hoje, 2, Atestado.CidQueVai("M54.5", false), false, null, Dra, Agora).Cid.Should().BeNull();

        Atestado.CidQueVai("M54.5", true).Should().Be("M54.5");
        Atestado.FraseDoCid("M54.5", true).Should().Be("com o CID M54.5");
        Atestado.FraseDoCid("  ", true).Should().Be("sem CID");
    }

    [Fact]
    public void Atestado_so_leva_cid_com_a_autorizacao_do_paciente()
    {
        var at = Aberto();
        var sem = () => Atestado.Emitir(at, Hoje, 2, "J02.9", false, null, Dra, Agora);
        sem.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "cid");

        var semCid = Atestado.Emitir(at, Hoje, 2, null, false, null, Dra, Agora);
        semCid.Cid.Should().BeNull();
        var comCid = Atestado.Emitir(at, Hoje, 2, "j029", true, null, Dra, Agora);
        comCid.Cid.Should().Be("J02.9");
        comCid.Codigo.Should().StartWith("AT-2026-").And.NotBe(semCid.Codigo);

        var dias = () => Atestado.Emitir(at, Hoje, -1, null, false, null, Dra, Agora);
        dias.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "dias");
    }

    [Fact]
    public void Prescricao_limpa_as_linhas_vazias_e_recusa_vazia_ou_longa()
    {
        var at = Aberto();
        var p = Prescricao.Emitir(at, ["  Dipirona 500 mg — 1 comprimido de 6/6 h se dor  ", "", "   ", "Soro fisiológico nasal"], null, Dra, Agora);
        p.Itens.Should().Equal("Dipirona 500 mg — 1 comprimido de 6/6 h se dor", "Soro fisiológico nasal");

        var vazia = () => Prescricao.Emitir(at, ["", " "], null, Dra, Agora);
        vazia.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "itens");
        var longa = () => Prescricao.Emitir(at, [new string('x', Prescricao.ItemMaximo + 1)], null, Dra, Agora);
        longa.Should().Throw<RegraVioladaException>().WithMessage("O item 1 passa*");
    }

    [Fact]
    public void Anexo_recusa_vazio_grande_e_data_futura()
    {
        var vazio = () => AnexoDoPaciente.ConferirAntes(TipoDeAnexo.Laudo, null, Hoje, 0);
        vazio.Should().Throw<RegraVioladaException>().WithMessage("O arquivo está vazio.");
        var grande = () => AnexoDoPaciente.ConferirAntes(TipoDeAnexo.Laudo, null, Hoje, AnexoDoPaciente.TamanhoMaximo + 1);
        grande.Should().Throw<RegraVioladaException>().WithMessage("*20 MB*");
        var futura = () => AnexoDoPaciente.ConferirAntes(TipoDeAnexo.Laudo, Hoje.AddDays(1), Hoje, 10);
        futura.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "data");
    }
}
