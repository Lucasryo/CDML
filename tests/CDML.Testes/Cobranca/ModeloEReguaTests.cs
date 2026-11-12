using CDML.Dominio.Cobranca;
using FluentAssertions;
using static CDML.Testes.Cobranca.Fabrica;

namespace CDML.Testes.Cobranca;

public class ModeloEReguaTests
{
    private static IReadOnlyDictionary<string, string> Valores(string nome = "MARIA EXEMPLO") =>
        ValoresDaMensagem.Montar(nome, [new ParcelaNaMensagem(1234.5m, D(5)), new ParcelaNaMensagem(100m, D(1))], 7, "PIX-FICTICIO", "Clínica Exemplo", "(00) 0000-0000");

    [Fact]
    public void Variaveis_sao_trocadas_em_pt_BR()
    {
        var modelo = new ModeloDeMensagem("Olá {primeiro_nome}", "{valor} desde {vencimento}, {dias_em_atraso} dias. {pix_copia_e_cola} {clinica} {telefone_clinica}", "{primeiro_nome}: {valor}");

        var pronta = modelo.Renderizar(Valores());

        pronta.Assunto.Should().Be("Olá Maria");
        pronta.Texto.Should().Be("R$ 1.334,50 desde 01/03/2027, 7 dias. PIX-FICTICIO Clínica Exemplo (00) 0000-0000");
        pronta.TextoCurto.Should().Be("Maria: R$ 1.334,50");
    }

    [Fact]
    public void Variavel_desconhecida_impede_salvar_com_frase_que_aponta_a_saida()
    {
        var modelo = new ModeloDeMensagem("Oi", "Olá {nome_completo}, {valor}", "ok");

        modelo.VariaveisDesconhecidas().Should().Equal("nome_completo");
        modelo.Validar().Should().ContainSingle().Which.Should().Contain("{nome_completo} não existe").And.Contain("{primeiro_nome}");
    }

    [Fact]
    public void Chave_sem_par_e_campos_vazios_sao_erros()
    {
        new ModeloDeMensagem("Oi", "Olá {primeiro_nome", "ok").Validar().Should().Contain(e => e.Contains("sem par"));
        new ModeloDeMensagem("", "", "").Validar().Should().HaveCount(3);
    }

    [Fact]
    public void Etapa_com_modelo_invalido_nao_entra_na_regua()
    {
        var regua = ReguaPadrao.Criar();
        var acao = () => regua.AdicionarEtapa(Guid.NewGuid(), "Nova", 45, CanalDeCobranca.Email, new ModeloDeMensagem("Oi", "{xyz}", "ok"));

        acao.Should().Throw<RegraDaCobrancaException>().WithMessage("*{xyz}*");
    }

    [Fact]
    public void Html_escapa_os_valores_e_quebra_paragrafos()
    {
        var modelo = new ModeloDeMensagem("Oi", "Olá {primeiro_nome}.\n\nParcelas:\n{parcelas}", "ok");

        var html = modelo.Renderizar(Valores("<b>Zé</b> Teste")).Html;

        html.Should().Contain("&lt;").And.NotContainAny("<b>", "<B>");
        html.Should().Contain("<p style=").And.Contain("<br>");
    }

    [Fact]
    public void Palavras_de_ameaca_geram_aviso_de_tom_sem_impedir_salvar()
    {
        var modelo = new ModeloDeMensagem("Último aviso", "Pague ou seu nome vai para o SPC e haverá protesto.", "ok");

        modelo.Validar().Should().BeEmpty();
        modelo.AvisosDeTom().Should().HaveCount(2).And.OnlyContain(a => a.Contains("art. 42"));
    }

    [Fact]
    public void Caixa_alta_gera_aviso_de_tom()
    {
        new ModeloDeMensagem("Oi", "PAGUE HOJE MESMO por favor", "ok").AvisosDeTom().Should().ContainSingle().Which.Should().Contain("caixa-alta");
        new ModeloDeMensagem("Oi", "Use o PIX abaixo. Responda PARAR.", "ok").AvisosDeTom().Should().BeEmpty();
    }

    [Fact]
    public void Regua_padrao_e_valida_sem_aviso_de_tom_e_nasce_desligada()
    {
        var regua = ReguaPadrao.Criar();

        regua.Ligada.Should().BeFalse("nada sai para paciente sem o gestor ligar");
        regua.Etapas.Select(e => e.DiasEmRelacaoAoVencimento).Should().Equal(-3, 0, 5, 12, 20, 30);
        regua.Etapas.Select(e => e.Canal).Should().Equal(CanalDeCobranca.Email, CanalDeCobranca.Email, CanalDeCobranca.TarefaWhatsApp,
            CanalDeCobranca.Email, CanalDeCobranca.TarefaWhatsApp, CanalDeCobranca.AvisoInterno);
        regua.Etapas.Should().OnlyContain(e => e.Modelo.Validar().Count == 0 && e.Modelo.AvisosDeTom().Count == 0);
        regua.Etapas.Where(e => e.Canal != CanalDeCobranca.AvisoInterno).Should().OnlyContain(e => e.Modelo.TextoCurto.Contains("PARAR"),
            "toda mensagem ao paciente diz como parar de receber");
        regua.MaiorAntecedenciaEmDias.Should().Be(3);
    }

    [Fact]
    public void Dois_dias_iguais_horario_fora_da_faixa_e_etapa_usada_sao_recusados()
    {
        var regua = ReguaPadrao.Criar();
        var modelo = new ModeloDeMensagem("Oi", "Texto", "Curto");

        FluentActions.Invoking(() => regua.AdicionarEtapa(Guid.NewGuid(), "Dup", 5, CanalDeCobranca.Email, modelo))
            .Should().Throw<RegraDaCobrancaException>().WithMessage("*uma mensagem por dia*");
        FluentActions.Invoking(() => regua.DefinirHorario(new TimeOnly(7, 0), new TimeOnly(18, 0)))
            .Should().Throw<RegraDaCobrancaException>().WithMessage("*08:00 e 20:00*");
        FluentActions.Invoking(() => regua.RemoverEtapa(regua.Etapas[0].Id, jaFoiUsada: true))
            .Should().Throw<RegraDaCobrancaException>().WithMessage("*Desligue-a*");
    }

    [Fact]
    public void Pausa_no_passado_ou_longe_demais_e_recusada()
    {
        FluentActions.Invoking(() => new PausaDaCobranca(Guid.NewGuid(), Ana, MotivoDaPausa.PromessaDePagamento, D(1), null, D(2), DateTimeOffset.Now, null, "x"))
            .Should().Throw<RegraDaCobrancaException>().WithMessage("*já passou*");
        FluentActions.Invoking(() => new PausaDaCobranca(Guid.NewGuid(), Ana, MotivoDaPausa.PromessaDePagamento, D(2).AddDays(91), null, D(2), DateTimeOffset.Now, null, "x"))
            .Should().Throw<RegraDaCobrancaException>().WithMessage("*90 dias*");
    }

    [Fact]
    public void Sem_chave_pix_a_mensagem_diz_para_falar_com_a_clinica()
    {
        var valores = ValoresDaMensagem.Montar("Ana", [new ParcelaNaMensagem(10m, D(1))], 0, null, "C", "T");

        valores["pix_copia_e_cola"].Should().Be(ValoresDaMensagem.SemPix);
    }
}
