using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Consultorio.v8;

/// <summary>As regras dos documentos, dos modelos de ficha e dos atalhos, sem banco (dados fictícios).</summary>
public class RegrasDosDocumentosTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    private static RegraVioladaException Recusa(Action a) => a.Should().Throw<RegraVioladaException>().Which;

    [Fact]
    public void Cada_documento_exige_o_que_precisa_e_ganha_o_titulo_padrao()
    {
        DocumentoClinico.Conferir(TipoDeDocumentoClinico.Laudo, null, "Texto do laudo.", null, null, false, null).Titulo.Should().Be("Laudo médico");
        Recusa(() => DocumentoClinico.Conferir(TipoDeDocumentoClinico.Laudo, null, "  ", null, null, false, null)).Campo.Should().Be("texto");

        Recusa(() => DocumentoClinico.Conferir(TipoDeDocumentoClinico.Encaminhamento, null, "Motivo.", null, null, false, null)).Campo.Should().Be("especialidade");
        var enc = DocumentoClinico.Conferir(TipoDeDocumentoClinico.Encaminhamento, null, "Motivo.", " Cardiologia ", null, false, null);
        (enc.Titulo, enc.Especialidade).Should().Be(("Encaminhamento a Cardiologia", "Cardiologia"));

        Recusa(() => DocumentoClinico.Conferir(TipoDeDocumentoClinico.TermoDeConsentimento, null, null, null, null, false, null)).Campo.Should().Be("texto");

        Recusa(() => DocumentoClinico.Conferir(TipoDeDocumentoClinico.ReceitaDeControleEspecial, null, null, null, null, false, ["", " "])).Campo.Should().Be("itens");
        var rce = DocumentoClinico.Conferir(TipoDeDocumentoClinico.ReceitaDeControleEspecial, null, "ignorado", null, null, false, [" Sertralina 50 mg, 30 (trinta) comprimidos ", ""]);
        (rce.Titulo, rce.Texto, rce.Itens.Single()).Should().Be(("Receita de controle especial", (string?)null, "Sertralina 50 mg, 30 (trinta) comprimidos"));
    }

    [Fact]
    public void O_cid_so_vai_com_a_concordancia_do_paciente_e_sai_no_formato_certo()
    {
        Recusa(() => DocumentoClinico.Conferir(TipoDeDocumentoClinico.Laudo, null, "Texto.", null, "M54.5", false, null)).Campo.Should().Be("cid");
        DocumentoClinico.Conferir(TipoDeDocumentoClinico.Laudo, null, "Texto.", null, "m545", true, null).Cid.Should().Be("M54.5");
    }

    [Fact]
    public void O_codigo_diz_o_tipo_e_o_ano()
    {
        var id = new Guid("1a2b3c4d-0000-0000-0000-000000000000");
        DocumentoClinico.Gerar(TipoDeDocumentoClinico.ReceitaDeControleEspecial, id, Agora).Should().Be("RC-2026-1A2B3C4D");
        DocumentoClinico.Gerar(TipoDeDocumentoClinico.TermoDeConsentimento, id, Agora).Should().StartWith("TC-");
    }

    [Fact]
    public void O_termo_troca_os_marcadores_e_a_frase_pronta_nasce_sem_nome()
    {
        ModeloDeTexto.Preencher("Eu, {Paciente}, autorizo {profissional} em {data}.", "Rosa Fictícia", "Dra. Exemplo", new DateOnly(2026, 11, 12))
            .Should().Be("Eu, Rosa Fictícia, autorizo Dra. Exemplo em 12/11/2026.");

        var frase = ModeloDeTexto.Criar(Guid.NewGuid(), TipoDeModeloDeTexto.FraseDaEvolucao, null, "Orientado sobre sinais de alarme; retorno antes se piorar.", Agora);
        frase.Nome.Should().Be("Orientado sobre sinais de alarm…");
        Recusa(() => ModeloDeTexto.Criar(Guid.NewGuid(), TipoDeModeloDeTexto.Laudo, null, "Texto.", Agora)).Campo.Should().Be("nome");
    }

    [Fact]
    public void O_modelo_de_ficha_confere_os_campos_e_serve_ao_dono_ou_a_especialidade()
    {
        var dono = Guid.NewGuid();
        Recusa(() => ModeloDeFicha.Criar(dono, UsoDoModeloDeFicha.Anamnese, "Vazio", null, [(" ", TipoDeCampo.Texto, null)], Agora)).Campo.Should().Be("campos");
        Recusa(() => ModeloDeFicha.Criar(dono, UsoDoModeloDeFicha.Anamnese, "Repetido", null, [("Fuma?", TipoDeCampo.SimNao, null), ("fuma?", TipoDeCampo.Texto, null)], Agora))
            .Message.Should().Contain("Dois campos");

        var meu = ModeloDeFicha.Criar(dono, UsoDoModeloDeFicha.Evolucao, "Retorno", null, [("Dor de 0 a 10", TipoDeCampo.Numero, "pontos"), ("Conduta", TipoDeCampo.Texto, "ignorada")], Agora);
        meu.Campos.Select(c => (c.Ordem, c.Unidade)).Should().Equal((1, "pontos"), (2, (string?)null));
        meu.ServePara(dono, null).Should().BeTrue();
        meu.ServePara(Guid.NewGuid(), "Clínica geral").Should().BeFalse("modelo sem especialidade é só de quem criou");

        var daEspecialidade = ModeloDeFicha.Criar(dono, UsoDoModeloDeFicha.Anamnese, "Check-up", "Clínica geral", [("Vacinas em dia?", TipoDeCampo.SimNao, null)], Agora);
        daEspecialidade.ServePara(Guid.NewGuid(), "clínica geral").Should().BeTrue();
        daEspecialidade.ServePara(Guid.NewGuid(), "Cardiologia").Should().BeFalse();
        daEspecialidade.Arquivar(Agora);
        daEspecialidade.ServePara(dono, null).Should().BeFalse("arquivado sai da lista");
    }

    [Fact]
    public void A_resposta_e_conferida_pelo_tipo_do_campo()
    {
        var m = ModeloDeFicha.Criar(Guid.NewGuid(), UsoDoModeloDeFicha.Anamnese, "Primeira consulta", null,
            [("Fuma?", TipoDeCampo.SimNao, null), ("Glicemia", TipoDeCampo.Numero, "mg/dL"), ("Queixa", TipoDeCampo.Texto, null)], Agora);
        var (sim, num, texto) = (m.Campos[0], m.Campos[1], m.Campos[2]);
        FichaPreenchida.Normalizar(sim, "Não").Should().Be("não");
        FichaPreenchida.Normalizar(sim, "s").Should().Be("sim");
        Recusa(() => FichaPreenchida.Normalizar(sim, "talvez")).Message.Should().Be("Fuma?: responda sim ou não.");
        FichaPreenchida.Normalizar(num, "98,50").Should().Be("98,5");
        Recusa(() => FichaPreenchida.Normalizar(num, "noventa")).Message.Should().Contain("só o número");
        FichaPreenchida.Normalizar(texto, "  ").Should().BeNull();
        FichaPreenchida.Resumo([("Fuma?", "não", null), ("Glicemia", "98,5", "mg/dL"), ("Queixa", null, null)]).Should().Be("Fuma?: não · Glicemia: 98,5 mg/dL");
    }

    [Fact]
    public void O_cid_favorito_sai_no_formato_do_cid()
    {
        CidFavorito.Criar(Guid.NewGuid(), "j069", "Resfriado", Agora).Cid.Should().Be("J06.9");
        Recusa(() => CidFavorito.Criar(Guid.NewGuid(), null, null, Agora)).Campo.Should().Be("cid");
    }

    [Fact]
    public void O_historico_diz_o_documento_pelo_tipo()
    {
        RotulosDosDocumentos.TituloNoHistorico(TipoDeDocumentoClinico.ReceitaDeControleEspecial, "x", 2).Should().Be("Receita de controle especial (2 itens)");
        RotulosDosDocumentos.TituloNoHistorico(TipoDeDocumentoClinico.Laudo, "Laudo médico", 0).Should().Be("Laudo médico");
        RotulosDosDocumentos.TituloNoHistorico(TipoDeDocumentoClinico.Laudo, "Relatório médico", 0).Should().Be("Laudo: Relatório médico", "o laudo antigo guarda o título com que saiu");
        RotulosDosDocumentos.TituloNoHistorico(TipoDeDocumentoClinico.TermoDeConsentimento, "Infiltração", 0).Should().Be("Termo: Infiltração");
    }
}
