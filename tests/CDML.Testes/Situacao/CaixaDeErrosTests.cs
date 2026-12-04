using CDML.Aplicacao.Situacao;
using CDML.Dominio.Situacao;
using CDML.Web.Situacao;
using FluentAssertions;
using Microsoft.Extensions.Logging;

namespace CDML.Testes.Situacao;

/// <summary>
/// v113, caixa de erros sem banco: a assinatura agrupa pelo tipo e pelo caminho no código e NUNCA leva a mensagem do erro (é ali
/// que um nome de paciente poderia vir); a fila da memória soma a rajada numa linha só, conta cada exceção uma vez e tem teto; o
/// erro resolvido reabre quando volta. Nomes e textos fictícios.
/// </summary>
public class CaixaDeErrosTests
{
    private const string Segredo = "Paciente Zuleica Fictícia, CPF 123.456.789-09, digitou: dor no peito";
    private static readonly DateTimeOffset Quando = new(2026, 12, 4, 14, 0, 0, TimeSpan.Zero);

    private static InvalidOperationException Estourar(string mensagem)
    {
        try
        {
            QuebrarAqui(mensagem);
        }
        catch (InvalidOperationException erro)
        {
            return erro;
        }

        throw new InvalidOperationException("não chega aqui");
    }

    private static void QuebrarAqui(string mensagem) => throw new InvalidOperationException(mensagem, new FormatException(mensagem));

    private static InvalidOperationException EstourarEmOutroLugar(string mensagem)
    {
        try
        {
            throw new InvalidOperationException(mensagem);
        }
        catch (InvalidOperationException erro)
        {
            return erro;
        }
    }

    [Fact]
    public void O_que_vai_para_a_caixa_nunca_leva_a_mensagem_do_erro()
    {
        var visto = AssinaturaDoErro.De(Estourar(Segredo), "/pacientes/{id}", "1.0.0+abc1234", Quando);

        foreach (var campo in new[] { visto.Assinatura, visto.Tipo, visto.Local, visto.Pilha, visto.Tela, visto.Versao })
        {
            campo.Should().NotContainAny("Zuleica", "123.456", "dor no peito", "digitou");
        }

        visto.Tipo.Should().Be("InvalidOperationException > FormatException");
        visto.Local.Should().Be("CaixaDeErrosTests.QuebrarAqui");
        visto.Pilha.Should().Contain("CDML.Testes.Situacao.CaixaDeErrosTests.QuebrarAqui").And.NotContain(" in ").And.NotContain(":line");
        visto.Assinatura.Should().HaveLength(ErroDoSistema.AssinaturaMaxima);
    }

    [Fact]
    public void A_mesma_falha_com_mensagens_diferentes_e_um_grupo_so_e_outra_falha_e_outro_grupo()
    {
        var a = AssinaturaDoErro.De(Estourar("Fulana Fictícia"), "/recepcao", "1.0.0", Quando);
        var b = AssinaturaDoErro.De(Estourar("Beltrano Fictício"), "/consultorio", "1.0.1", Quando.AddMinutes(1));
        var outra = AssinaturaDoErro.De(EstourarEmOutroLugar("Fulana Fictícia"), "/recepcao", "1.0.0", Quando);

        b.Assinatura.Should().Be(a.Assinatura, "a tela, a versão e a mensagem não entram na assinatura");
        outra.Assinatura.Should().NotBe(a.Assinatura);
    }

    [Fact]
    public void Erro_sem_pilha_ainda_tem_assinatura_e_lugar()
    {
        var visto = AssinaturaDoErro.De(new TimeoutException(Segredo), "", "1.0.0", Quando);
        visto.Local.Should().Be("(sem pilha)");
        visto.Tela.Should().Be("/");
        visto.Assinatura.Should().HaveLength(64);
    }

    [Fact]
    public void A_rajada_do_mesmo_erro_vira_uma_linha_e_a_mesma_excecao_conta_uma_vez()
    {
        var fila = new ErrosPorGravar();
        var primeira = Estourar("a");
        fila.Somar(primeira, "/recepcao", "1.0.0", Quando).Should().BeTrue();
        fila.Somar(primeira, "/recepcao", "1.0.0", Quando).Should().BeFalse("a tela e o servidor registram a mesma exceção: conta uma vez");
        fila.Somar(Estourar("b"), "/recepcao/caixa", "1.0.0", Quando.AddSeconds(5)).Should().BeTrue();
        fila.Somar(EstourarEmOutroLugar("c"), "/", "1.0.0", Quando).Should().BeTrue();

        var lote = fila.Esvaziar();
        lote.Should().HaveCount(2);
        var repetido = lote.Single(v => v.Local == "CaixaDeErrosTests.QuebrarAqui");
        repetido.Vezes.Should().Be(2);
        repetido.PrimeiraVez.Should().Be(Quando);
        repetido.UltimaVez.Should().Be(Quando.AddSeconds(5));
        repetido.Tela.Should().Be("/recepcao/caixa", "fica a tela da última vez");
        fila.Esvaziar().Should().BeEmpty();
    }

    [Fact]
    public void Lote_que_nao_gravou_volta_para_a_fila_somando_com_o_que_chegou_depois()
    {
        var fila = new ErrosPorGravar();
        fila.Somar(Estourar("a"), "/recepcao", "1.0.0", Quando);
        var lote = fila.Esvaziar();
        fila.Somar(Estourar("b"), "/recepcao", "1.0.0", Quando.AddMinutes(1));

        fila.Devolver(lote);

        var deNovo = fila.Esvaziar().Should().ContainSingle().Subject;
        deNovo.Vezes.Should().Be(2);
        deNovo.PrimeiraVez.Should().Be(Quando);
        deNovo.UltimaVez.Should().Be(Quando.AddMinutes(1));
    }

    [Fact]
    public void A_fila_tem_teto_e_conta_o_que_ficou_de_fora()
    {
        var fila = new ErrosPorGravar();
        for (var i = 0; i < ErrosPorGravar.AssinaturasNoMaximo + 3; i++)
        {
            fila.SomarVisto(new ErroVisto(i.ToString("x64", System.Globalization.CultureInfo.InvariantCulture), "T", "L", "P", "/", "1.0.0", 1, Quando, Quando));
        }

        fila.Descartados.Should().Be(3);
        fila.Esvaziar().Should().HaveCount(ErrosPorGravar.AssinaturasNoMaximo);
    }

    [Fact]
    public void O_ouvinte_do_registro_pega_so_erro_com_excecao_e_nao_o_que_acontece_enquanto_a_caixa_grava()
    {
        var fila = new ErrosPorGravar();
        using var captura = new CapturaDeErros(fila, TimeProvider.System, new Microsoft.AspNetCore.Http.HttpContextAccessor());
        var log = captura.CreateLogger("Qualquer");

        Registrar(log, LogLevel.Error, null, "erro sem exceção: " + Segredo);
        Registrar(log, LogLevel.Warning, Estourar("aviso"), "aviso com exceção");
        Registrar(log, LogLevel.Error, new OperationCanceledException(), "a pessoa saiu da tela");
        fila.Esvaziar().Should().BeEmpty("só entra erro (Error ou pior) com exceção, e cancelamento não é erro");

        CapturaDeErros.Gravando.Value = true;
        Registrar(log, LogLevel.Error, Estourar("da própria caixa"), "banco fora do ar");
        CapturaDeErros.Gravando.Value = false;
        fila.Esvaziar().Should().BeEmpty("o erro de gravar a caixa não volta para a caixa");

        Medidores.TelaAgora.Value = "/pacientes/{id}";
        Registrar(log, LogLevel.Error, Estourar(Segredo), "Parte da tela quebrou: " + Segredo);
        Medidores.TelaAgora.Value = null;
        var visto = fila.Esvaziar().Should().ContainSingle().Subject;
        visto.Tela.Should().Be("/pacientes/{id}");
        (visto.Tipo + visto.Local + visto.Pilha).Should().NotContain("Zuleica");
    }

    [Fact]
    public void O_registro_do_banco_fica_de_fora_e_a_fila_sabe_desde_quando_nao_grava()
    {
        var fila = new ErrosPorGravar();
        using var captura = new CapturaDeErros(fila, TimeProvider.System, new Microsoft.AspNetCore.Http.HttpContextAccessor());

        // A recusa tratada (registro repetido) sai em erro no registro do EF: não é erro não tratado.
        Registrar(captura.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command"), LogLevel.Error, Estourar("comando falhou"), "Failed executing DbCommand");
        Registrar(captura.CreateLogger("Microsoft.EntityFrameworkCore.Update"), LogLevel.Error, Estourar("salvar falhou"), "An exception occurred");
        fila.Esperando.Should().Be(0);

        // Prova negativa: a mesma exceção por outra categoria entra, e fora de uma tela diz que foi fora de tela.
        Registrar(captura.CreateLogger("CDML.Web.Qualquer"), LogLevel.Error, Estourar("de verdade"), "erro não tratado");
        fila.Esperando.Should().Be(1);

        fila.NaoGravaDesde.Should().BeNull();
        fila.GravacaoFalhou(Quando);
        fila.GravacaoFalhou(Quando.AddMinutes(20));
        fila.NaoGravaDesde.Should().Be(Quando, "vale a primeira falha seguida");
        fila.GravacaoDeuCerto();
        fila.NaoGravaDesde.Should().BeNull();
        fila.Esvaziar().Should().ContainSingle().Which.Tela.Should().Be("(fora de tela)");
    }

    private static void Registrar(ILogger log, LogLevel nivel, Exception? erro, string texto) => log.Log(nivel, default, texto, erro, (t, _) => t);

    [Fact]
    public void Resolvido_que_volta_a_acontecer_reabre_sozinho_e_guarda_que_voltou()
    {
        var erro = ErroDoSistema.Registrar(new string('a', 64), "InvalidOperationException", "X.Y", "CDML.X.Y", "/recepcao", "1.0.0", 3, Quando, Quando);
        erro.Resolver("Master Fictício", Quando.AddHours(1)).Should().BeTrue();
        erro.Resolver("Outra Pessoa", Quando.AddHours(2)).Should().BeFalse("já estava resolvido");
        erro.ResolvidoPor.Should().Be("Master Fictício");

        erro.Somar(2, "/consultorio", "1.0.1", Quando.AddDays(1));

        erro.Resolvido.Should().BeFalse();
        erro.ResolvidoPor.Should().BeNull();
        erro.Reaberturas.Should().Be(1);
        erro.Contagem.Should().Be(5);
        erro.Tela.Should().Be("/consultorio");
        erro.Versao.Should().Be("1.0.1");
        erro.PrimeiraVez.Should().Be(Quando);
        erro.UltimaVez.Should().Be(Quando.AddDays(1));
    }
}
