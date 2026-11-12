using System.Text;
using CDML.Aplicacao.Acesso;
using CDML.Dominio.Acesso;
using CDML.Infraestrutura.Identidade;
using FluentAssertions;

namespace CDML.Testes.Acesso;

/// <summary>Os algoritmos puros: TOTP, Base32, hash de senha, política, segredos e catálogo. Sem banco.</summary>
public class AlgoritmosDoAcessoTests
{
    private static readonly byte[] SegredoDaRfc = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1111111111L, "050471")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    public void Totp_bate_com_os_vetores_da_RFC_6238(long segundos, string esperado)
    {
        // A RFC lista 8 algarismos; os 6 da direita são o código de 6 que os aplicativos mostram.
        Totp.Codigo(SegredoDaRfc, Totp.Passo(DateTimeOffset.FromUnixTimeSeconds(segundos))).Should().Be(esperado);
    }

    [Fact]
    public void Totp_aceita_um_passo_de_folga_para_cada_lado_e_nao_dois()
    {
        var agora = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var passo = Totp.Passo(agora);

        Totp.Conferir(SegredoDaRfc, Totp.Codigo(SegredoDaRfc, passo - 1), agora, 0).Should().Be(passo - 1);
        Totp.Conferir(SegredoDaRfc, Totp.Codigo(SegredoDaRfc, passo + 1), agora, 0).Should().Be(passo + 1);
        Totp.Conferir(SegredoDaRfc, Totp.Codigo(SegredoDaRfc, passo - 2), agora, 0).Should().BeNull();
        Totp.Conferir(SegredoDaRfc, Totp.Codigo(SegredoDaRfc, passo + 2), agora, 0).Should().BeNull();
    }

    [Fact]
    public void Totp_nao_aceita_o_mesmo_codigo_duas_vezes()
    {
        var agora = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var codigo = Totp.Codigo(SegredoDaRfc, Totp.Passo(agora));
        var aceito = Totp.Conferir(SegredoDaRfc, codigo, agora, 0);

        aceito.Should().NotBeNull();
        Totp.Conferir(SegredoDaRfc, codigo, agora, aceito!.Value).Should().BeNull("o passo já foi usado");
    }

    [Theory]
    [InlineData("287 082")]
    [InlineData("287-082")]
    [InlineData(" 287082 ")]
    public void Totp_ignora_espaco_e_hifen_que_a_pessoa_digita(string digitado)
    {
        Totp.Conferir(SegredoDaRfc, digitado, DateTimeOffset.FromUnixTimeSeconds(59), 0).Should().NotBeNull();
    }

    [Theory]
    [InlineData(null, "Digite o código de 6 números que aparece no aplicativo.")]
    [InlineData("418 2", "Faltam 2 números. O código muda a cada 30 segundos: use o que aparece agora.")]
    [InlineData("41823", "Falta 1 número. O código muda a cada 30 segundos: use o que aparece agora.")]
    [InlineData("4182366", "O código tem só 6 números. Confira e digite de novo.")]
    [InlineData("418 236", null)]
    public void Formato_do_codigo_e_conferido_antes_de_gastar_tentativa(string? digitado, string? frase)
    {
        ServicoDeEntrada.ConferirFormatoDoCodigo(digitado).Should().Be(frase);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("f", "MY")]
    [InlineData("foo", "MZXW6")]
    [InlineData("foobar", "MZXW6YTBOI")]
    public void Base32_segue_a_RFC_4648(string texto, string esperado)
    {
        Base32.Codificar(Encoding.ASCII.GetBytes(texto)).Should().Be(esperado);
        Encoding.ASCII.GetString(Base32.Decodificar(esperado)).Should().Be(texto);
    }

    [Fact]
    public void Endereco_do_aplicativo_leva_emissor_conta_e_segredo()
    {
        var endereco = Totp.EnderecoParaAplicativo("CDML", "gestor@clinica.exemplo", Encoding.ASCII.GetBytes("foobar"));

        endereco.Should().Be("otpauth://totp/CDML:gestor%40clinica.exemplo?secret=MZXW6YTBOI&issuer=CDML&algorithm=SHA1&digits=6&period=30");
    }

    [Fact]
    public void Hash_de_senha_confere_a_certa_recusa_a_errada_e_nunca_repete_o_sal()
    {
        var hash = new HashDeSenhaPbkdf2(1_000);
        var a = hash.Calcular("uma frase bem comprida");
        var b = hash.Calcular("uma frase bem comprida");

        a.Should().StartWith("pbkdf2-sha256$1000$").And.NotBe(b);
        hash.Conferir("uma frase bem comprida", a).Should().Be(ConferenciaDeSenha.Certa);
        hash.Conferir("uma frase bem comprid", a).Should().Be(ConferenciaDeSenha.Errada);
        hash.Conferir("qualquer", "lixo$sem$formato").Should().Be(ConferenciaDeSenha.Errada);
        hash.Conferir("qualquer", "pbkdf2-sha256$abc$@@$@@").Should().Be(ConferenciaDeSenha.Errada);
    }

    [Fact]
    public void Hash_calculado_com_menos_iteracoes_pede_recalculo_na_entrada()
    {
        var antigo = new HashDeSenhaPbkdf2(1_000).Calcular("uma frase bem comprida");

        new HashDeSenhaPbkdf2(2_000).Conferir("uma frase bem comprida", antigo).Should().Be(ConferenciaDeSenha.CertaPrecisaRecalcular);
    }

    [Fact]
    public void O_padrao_de_producao_e_600_mil_iteracoes()
    {
        HashDeSenhaPbkdf2.IteracoesAtuais.Should().Be(600_000);
    }

    [Theory]
    [InlineData("curta", "Use pelo menos 12 caracteres. Uma frase curta que você lembre funciona bem.")]
    [InlineData("aaaaaaaaaaaaaaab", "A senha repete quase o mesmo caractere. Use uma frase com palavras diferentes.")]
    [InlineData("financeiro-da-casa", "A senha não pode conter o seu e-mail.")]
    [InlineData("password1234", "Essa senha está entre as mais usadas. Escolha outra.")]
    [InlineData("cafe com pao de queijo", null)]
    public void Politica_de_senha_explica_o_que_fazer(string senha, string? frase)
    {
        PoliticaDeSenha.Conferir(senha, "financeiro@clinica.exemplo").Should().Be(frase);
    }

    [Fact]
    public void Senha_provisoria_e_codigo_de_recuperacao_sao_legiveis_e_passam_na_politica()
    {
        var provisoria = Segredos.SenhaProvisoria();
        var codigo = Segredos.CodigoDeRecuperacao();

        provisoria.Should().MatchRegex("^[a-z2-9]{4}(-[a-z2-9]{4}){3}$").And.NotContainAny("0", "1", "l", "o", "i");
        PoliticaDeSenha.Conferir(provisoria, "pessoa@clinica.exemplo").Should().BeNull();
        codigo.Should().MatchRegex("^[a-z2-9]{5}-[a-z2-9]{5}$");
        Segredos.Resumo(codigo.ToUpperInvariant().Replace("-", " ", StringComparison.Ordinal)).Should().Be(Segredos.Resumo(codigo));
    }

    [Fact]
    public void Bloqueio_vem_na_quinta_falha_seguida_e_dura_15_minutos()
    {
        var agora = new DateTimeOffset(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);
        var usuario = new Usuario("Pessoa", "p@clinica.exemplo", Guid.NewGuid(), "hash", agora, agora.AddHours(1));

        Enumerable.Range(0, 4).Select(_ => usuario.RegistrarFalha(agora)).ToList().Should().AllBeEquivalentTo(false);
        usuario.RegistrarFalha(agora).Should().BeTrue();
        usuario.EstaBloqueado(agora.AddMinutes(14)).Should().BeTrue();
        usuario.EstaBloqueado(agora.AddMinutes(15)).Should().BeFalse();
    }

    [Fact]
    public void Permissoes_efetivas_somam_extras_tiram_retiradas_e_do_gestor_nada_se_tira()
    {
        var agora = DateTimeOffset.UtcNow;
        var financeiro = new Perfil("Financeiro", false, PerfilDePartida.Financeiro, ["Financeiro.Pagar", "Financeiro.Ver"]);
        var gestor = new Perfil("Gestor", true, PerfilDePartida.Nenhum, []);
        var todas = new[] { "Financeiro.Pagar", "Financeiro.Ver", "Financeiro.Estornar", "Acessos.Gerenciar" };
        var usuario = new Usuario("Pessoa", "p@clinica.exemplo", financeiro.Id, "hash", agora, agora);
        usuario.DefinirAcessos(financeiro.Id, ["Financeiro.Estornar"], ["Financeiro.Pagar"]);

        usuario.PermissoesEfetivas(financeiro, todas).Should().BeEquivalentTo("Financeiro.Ver", "Financeiro.Estornar");
        usuario.PermissoesEfetivas(gestor, todas).Should().BeEquivalentTo(todas);
    }

    [Fact]
    public void Catalogo_acha_as_permissoes_declaradas_nos_modulos_sem_registro()
    {
        var catalogo = new CatalogoDePermissoes(CatalogoDePermissoes.AssembliesDoSistema());

        catalogo.Existe(PermissoesDoAcesso.Gerenciar).Should().BeTrue();
        catalogo.Achar(PermissoesDoAcesso.Gerenciar)!.Area.Should().Be("Usuários e acessos");
        catalogo.Todas.Should().OnlyHaveUniqueItems(p => p.Codigo);
        catalogo.Todas.Should().NotContain(p => p.Codigo.StartsWith("Teste.", StringComparison.Ordinal), "o projeto de testes fica fora da varredura");
    }

    [Fact]
    public void Catalogo_le_area_rotulo_e_perfis_de_partida()
    {
        var catalogo = new CatalogoDePermissoes([typeof(PermissoesDeExemplo)]);

        catalogo.Achar(PermissoesDeExemplo.Pagar).Should().BeEquivalentTo(
            new PermissaoDeclarada("Teste.Pagar", "Teste", "Contas a pagar", "pagar", null, PerfilDePartida.Financeiro));
    }

    [Fact]
    public void Catalogo_recusa_codigo_repetido_com_frase_do_que_corrigir()
    {
        var acao = () => new CatalogoDePermissoes([typeof(PermissoesDeExemplo), typeof(PermissaoRepetida)]);

        acao.Should().Throw<InvalidOperationException>().WithMessage("*mais de uma vez*Teste.Pagar*");
    }

    [Fact]
    public void Catalogo_recusa_codigo_fora_do_formato()
    {
        var acao = () => new CatalogoDePermissoes([typeof(PermissaoMalEscrita)]);

        acao.Should().Throw<InvalidOperationException>().WithMessage("*\"financeiro pagar\"*Modulo.Acao*");
    }

    public static class PermissoesDeExemplo
    {
        [Permissao("Contas a pagar", "pagar", PerfisDePartida = PerfilDePartida.Financeiro)]
        public const string Pagar = "Teste.Pagar";

        [Permissao("Guias", "dar baixa", PerfisDePartida = PerfilDePartida.Faturamento | PerfilDePartida.Financeiro)]
        public const string DarBaixa = "Teste.DarBaixa";

        [Permissao("Fechamento", "fechar o mês")]
        public const string FecharMes = "Teste.FecharMes";
    }

    public static class PermissaoRepetida
    {
        [Permissao("Outra área", "pagar")]
        public const string MesmoCodigo = "Teste.Pagar";
    }

    public static class PermissaoMalEscrita
    {
        [Permissao("Área", "pagar")]
        public const string Errada = "financeiro pagar";
    }
}

public class ModoDasTelasDeEntradaTests
{
    [Theory]
    [InlineData("/entrar", true)]
    [InlineData("/entrar/codigo", true)]
    [InlineData("/Entrar/aplicativo", true)]
    [InlineData("/entrarx", false)]
    [InlineData("/acessos", false)]
    [InlineData("/minha-conta", false)]
    [InlineData("/", false)]
    public void Telas_de_entrada_ficam_sem_circuito_e_o_resto_interativo(string caminho, bool deEntrada)
    {
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Request.Path = caminho;

        CDML.Web.Entrada.ModoDasTelasDeEntrada.EhTelaDeEntrada(caminho).Should().Be(deEntrada);
        (CDML.Web.Entrada.ModoDasTelasDeEntrada.Para(http) is null).Should().Be(deEntrada);
        CDML.Web.Entrada.ModoDasTelasDeEntrada.Para(null).Should().NotBeNull();
    }
}

public class SituacaoDoEmailNaEntradaTests
{
    [Theory]
    [InlineData(CDML.Integracoes.Email.ModoDeEmail.Desligado, false, CDML.Aplicacao.Portas.SituacaoDoEnvioDeEmail.Desligado)]
    [InlineData(CDML.Integracoes.Email.ModoDeEmail.Arquivo, false, CDML.Aplicacao.Portas.SituacaoDoEnvioDeEmail.FaltaConfigurar)]
    [InlineData(CDML.Integracoes.Email.ModoDeEmail.Arquivo, true, CDML.Aplicacao.Portas.SituacaoDoEnvioDeEmail.SoEmArquivo)]
    [InlineData(CDML.Integracoes.Email.ModoDeEmail.Resend, false, CDML.Aplicacao.Portas.SituacaoDoEnvioDeEmail.FaltaConfigurar)]
    [InlineData(CDML.Integracoes.Email.ModoDeEmail.Resend, true, CDML.Aplicacao.Portas.SituacaoDoEnvioDeEmail.Ligado)]
    public void Cada_modo_tem_a_sua_situacao(CDML.Integracoes.Email.ModoDeEmail modo, bool configurado, CDML.Aplicacao.Portas.SituacaoDoEnvioDeEmail esperada)
    {
        CDML.Web.Entrada.SituacaoDoEmailNaEntrada.Calcular(modo, configurado).Should().Be(esperada);
    }

    [Fact]
    public void So_o_modo_ligado_promete_caixa_de_entrada()
    {
        foreach (var s in Enum.GetValues<CDML.Aplicacao.Portas.SituacaoDoEnvioDeEmail>())
        {
            var textos = CDML.Web.Entrada.SituacaoDoEmailNaEntrada.Explicacao(s) + CDML.Web.Entrada.SituacaoDoEmailNaEntrada.Aceito(s);
            if (s == CDML.Aplicacao.Portas.SituacaoDoEnvioDeEmail.Ligado)
            {
                textos.Should().Contain("Mandamos");
            }
            else if (s == CDML.Aplicacao.Portas.SituacaoDoEnvioDeEmail.SoEmArquivo)
            {
                textos.Should().NotContain("Mandamos").And.Contain("gravado em arquivo").And.NotContain("caixa de spam");
            }
            else
            {
                CDML.Web.Entrada.SituacaoDoEmailNaEntrada.TemFormulario(s).Should().BeFalse();
                CDML.Web.Entrada.SituacaoDoEmailNaEntrada.Explicacao(s).Should().NotContain("Mandamos");
            }
        }
    }
}
