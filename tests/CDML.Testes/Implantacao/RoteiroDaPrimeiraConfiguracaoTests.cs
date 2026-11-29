using Bunit;
using CDML.Aplicacao.Implantacao;
using CDML.Testes.Telas;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Ligacoes;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Implantacao;

/// <summary>A regra do roteiro (quando cada passo está pronto) e a tela que a desenha. Só dados fictícios.</summary>
public class RoteiroDaPrimeiraConfiguracaoTests : ContextoDasTelas
{
    private static readonly FatosDaClinica Tudo = new([], 3, 0, 2, 0, 12, true, [], 4);
    private static readonly FatosDaClinica Nada = new(["o nome da clínica", "a razão social", "o CNPJ", "o endereço", "o telefone"], 0, 0, 0, 0, 0, false,
        ["a conta do PIX", "a conta dos cartões", "a categoria da receita"], 0);

    [Fact]
    public void Clinica_configurada_esta_pronta_para_abrir_com_os_cinco_passos_na_ordem()
    {
        // Rodada v88: Profissionais, Grade da agenda e Usuários viraram um passo só, "Profissionais completos".
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo);
        r.Passos.Select(p => p.Id).Should().Equal("clinica", "profissionais", "salas", "particular", "pagamento");
        r.Passos.Single(p => p.Id == "profissionais").Rotulo.Should().Be("Profissionais completos");
        r.ProntoParaAbrir.Should().BeTrue();
        r.Proximo.Should().BeNull();
        r.Prontos.Should().Be(5);
    }

    [Fact]
    public void Clinica_nova_comeca_pelos_dados_da_clinica_e_cada_passo_diz_o_que_falta()
    {
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(Nada);
        r.Prontos.Should().Be(0);
        r.Proximo!.Id.Should().Be("clinica");
        r.Passos[0].Frase.Should().Be("Falta o nome da clínica, a razão social, o CNPJ, o endereço e o telefone.");
        r.Passos.Single(p => p.Id == "profissionais").Frase.Should().Be("Nenhum profissional cadastrado.");
        // Dono, 26/11/2026: a conta do caixa e a categoria da receita nascem sozinhas (caixa simples: nada de abrir caixa); o passo pede só a conta do PIX e dos cartões.
        r.Passos.Single(p => p.Id == "pagamento").Should().Match<PassoDaConfiguracao>(p => p.Endereco == "configuracao/a-clinica/recebimentos"
            && p.Frase == "Defina a conta do PIX e a conta dos cartões. Enquanto isso, o primeiro recebimento usa o banco cadastrado (ou cria \"Recebimentos no banco\").");
    }

    [Fact]
    public void Profissionais_completos_fica_pronto_com_profissional_ativo_e_nao_exige_agenda()
    {
        // v91 (dono, a pedido da cliente): a grade saiu; o passo não exige agenda (os horários vêm do horário da clínica).
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { ProfissionaisSemGrade = 2 });
        r.Passos.Single(p => p.Id == "profissionais").Should().Match<PassoDaConfiguracao>(p => p.Pronto && p.Frase == "3 profissionais ativos."
            && p.Endereco == "configuracao/profissionais");
        r.Passos.Should().NotContain(p => p.Frase.Contains("sem agenda", StringComparison.Ordinal));
        RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { ProfissionaisSemGrade = 0, OutrosUsuariosAtivos = 0 }).Passos.Single(p => p.Id == "profissionais")
            .Should().Match<PassoDaConfiguracao>(p => p.Pronto && p.Frase == "3 profissionais ativos.");
        RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { ProfissionaisAtivos = 0, ProfissionaisSemGrade = 0 }).Passos.Single(p => p.Id == "profissionais").Pronto
            .Should().BeFalse("sem profissional ativo não há com quem abrir");
    }

    [Fact]
    public void Com_a_conta_do_caixa_o_que_falta_do_pagamento_se_resolve_na_tabela_do_particular()
    {
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { FormasDoBalcaoQueFaltam = ["a conta do PIX"] });
        r.Passos.Single(p => p.Id == "pagamento").Should().Match<PassoDaConfiguracao>(p => p.Endereco == "configuracao/a-clinica/recebimentos"
            && p.Frase == "Defina a conta do PIX. Enquanto isso, o primeiro recebimento usa o banco cadastrado (ou cria \"Recebimentos no banco\").");
        // Só a categoria da receita faltando: nasce sozinha (1.01), o passo não segura.
        RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { FormasDoBalcaoQueFaltam = ["a categoria da receita"] }).Passos.Single(p => p.Id == "pagamento").Pronto.Should().BeTrue();
        // B20 (bug bounty v13): cada passo abre na aba ou no editor que resolve o passo, não na primeira aba da tela.
        r.Passos.Single(p => p.Id == "clinica").Endereco.Should().Be("configuracao/a-clinica");
    }

    [Fact]
    public void Plano_de_contas_vazio_nasce_no_primeiro_recebimento_e_a_conta_por_padrao_pede_conferencia()
    {
        // Dono, 26/11/2026: o plano inicial nasce sozinho no primeiro recebimento (o botão "Carregar o plano inicial" continua na tela).
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { PlanoDeContasVazio = true });
        r.PlanoDeContasVazio.Should().BeTrue();
        var passo = r.Passos.Single(p => p.Id == RoteiroDaPrimeiraConfiguracao.Pagamento);
        passo.Situacao.Should().Be(SituacaoDoPasso.Pronto, "não trava a recepção");
        passo.Frase.Should().EndWith("Sem travar a recepção: o plano de contas inicial nasce no primeiro recebimento.");
        RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo).PlanoDeContasVazio.Should().BeFalse();

        // A conta do PIX e dos cartões escolhida pelo padrão segura o passo até alguém conferir.
        var porPadrao = RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { ContaDoBalcaoPorPadrao = "Recebimentos no banco" });
        porPadrao.Passos.Single(p => p.Id == RoteiroDaPrimeiraConfiguracao.Pagamento).Situacao.Should().Be(SituacaoDoPasso.Falta);
        porPadrao.ProntoParaAbrir.Should().BeFalse();
    }

    [Fact]
    public void Nao_lido_nunca_parece_pronto_nem_vazio()
    {
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(new FatosDaClinica(null, null, null, null, null, null, null, null, null));
        r.Passos.Should().OnlyContain(p => p.Situacao == SituacaoDoPasso.NaoLido);
        r.ProntoParaAbrir.Should().BeFalse();
    }

    [Fact]
    public void Campos_da_clinica_e_formas_do_balcao_que_faltam_vem_do_que_esta_em_branco()
    {
        PrimeiraConfiguracaoSobreAsTelas.CamposQueFaltam(new DadosDaClinica("Clínica Exemplo Ltda", "Clínica Exemplo", "  ", null, "(11) 0000-0000"))
            .Should().Equal("o CNPJ", "o endereço");
        PrimeiraConfiguracaoSobreAsTelas.FormasQueFaltam(new CDML.Aplicacao.Recepcao.ContasDoBalcao(Guid.NewGuid(), null, Guid.NewGuid(), [], [], [], false, null, null))
            .Should().Equal("a conta dos cartões");
    }

    [Fact]
    public void So_o_primeiro_passo_que_a_pessoa_resolve_leva_o_botao_cheio_e_os_outros_que_faltam_o_de_texto()
    {
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { SalasAtivas = 0, PrecosVigentes = 0, ProfissionaisAtivos = 0 });
        bool Pode(string href) => href != "configuracao/profissionais";
        var acoes = r.Passos.ToDictionary(p => p.Id, p => PassosDaPrimeiraConfiguracao.Acao(r, p, Pode));
        acoes["salas"].Should().Be(AcaoDoPasso.Principal);
        acoes["particular"].Should().Be(AcaoDoPasso.Texto);
        acoes["profissionais"].Should().Be(AcaoDoPasso.Nenhuma, "sem permissão de abrir Profissionais, nada de botão que leva a 'sem permissão'");
        acoes.Values.Count(a => a == AcaoDoPasso.Principal).Should().Be(1, "uma ação principal por vista");
        r.Passos.Where(p => p.Pronto).Should().OnlyContain(p => acoes[p.Id] == AcaoDoPasso.Abrir, "todo passo abre a tela dele, também o pronto");
        PassosDaPrimeiraConfiguracao.Progresso(r).Should().Be(("Faltam 3 passos", "atencao"));
        PassosDaPrimeiraConfiguracao.Situacao(r.Passos.Single(p => p.Id == "salas")).Should().Be(("Falta", "atencao"));
    }

    [Fact]
    public void Sem_permissao_no_primeiro_que_falta_o_botao_cheio_vai_para_o_proximo_que_a_pessoa_resolve()
    {
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { SalasAtivas = 0, PrecosVigentes = 0 });
        PassosDaPrimeiraConfiguracao.Acao(r, r.Passos.Single(p => p.Id == "particular"), href => !href.Contains("salas", StringComparison.Ordinal))
            .Should().Be(AcaoDoPasso.Principal);
    }

    private sealed class RoteiroFixo(Func<RoteiroAvaliado> ler) : IPrimeiraConfiguracao
    {
        public Task<RoteiroAvaliado> AvaliarAsync(CancellationToken ct = default) => Task.FromResult(ler());
    }

    [Fact]
    public void Tela_mostra_os_passos_numa_tabela_e_so_o_proximo_tem_a_acao_principal()
    {
        Services.AddScoped<IPrimeiraConfiguracao>(_ => new RoteiroFixo(() => RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { PrecosVigentes = 0 })));
        var tela = RenderComponent<PrimeiraConfiguracao>();
        Esperar(tela, () => tela.FindAll("[data-roteiro]").Count == 1);
        tela.FindAll("tr[data-passo]").Should().HaveCount(5, "os cinco passos (v88) numa tabela na largura toda");
        tela.Find("[data-progresso]").TextContent.Should().Contain("Falta 1 passo");
        tela.FindAll("[data-abrir-passo]").Should().HaveCount(4, "os passos prontos também abrem (para rever)");
        tela.FindAll(".botao--principal").Should().ContainSingle("uma ação principal: o Configurar do próximo passo");
        tela.FindAll("[data-configurar]").Should().ContainSingle().Which.GetAttribute("data-configurar").Should().Be("particular");
        tela.Markup.Should().NotContain("4/5").And.NotContain("Primeira configuração ·", "o progresso fica só no selo do cabeçalho");
    }

    [Fact]
    public void Tela_com_tudo_pronto_leva_a_recepcao_e_com_falha_oferece_tentar_de_novo()
    {
        Services.AddScoped<IPrimeiraConfiguracao>(_ => new RoteiroFixo(() => RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo)));
        var tela = RenderComponent<PrimeiraConfiguracao>();
        Esperar(tela, () => tela.FindAll("[data-abrir-o-dia]").Count == 1);
        tela.Find("[data-progresso]").TextContent.Should().Contain("Pronta para abrir");

        using var outro = new ContextoDasTelas();
        outro.Services.AddScoped<IPrimeiraConfiguracao>(_ => new RoteiroFixo(() => throw new InvalidOperationException("banco fora")));
        var falha = outro.RenderComponent<PrimeiraConfiguracao>();
        Esperar(falha, () => falha.FindAll(".falha, [data-falha]").Count > 0 || falha.Markup.Contains("Falha ao conferir a configuração"));
        falha.Markup.Should().Contain("Falha ao conferir a configuração");
        falha.FindAll("[data-roteiro]").Should().BeEmpty();
    }

    [Fact]
    public async Task Sobre_a_previa_le_os_cinco_passos_sem_falhar()
    {
        var servico = Services.GetRequiredService<IPrimeiraConfiguracao>();
        var r = await servico.AvaliarAsync();
        r.Passos.Should().HaveCount(8, "o que a clínica usa (v88, o Master lê), os cinco de base (v88), a chave PIX e a NFS-e (D052); v95: o passo das especialidades saiu");
        r.Passos.Should().NotContain(p => p.Id == RoteiroDaPrimeiraConfiguracao.QuemAtende);
        r.Passos[0].Id.Should().Be(RoteiroDaPrimeiraConfiguracao.OQueUsa);
        r.Passos[2].Id.Should().Be(RoteiroDaPrimeiraConfiguracao.Profissionais, "Profissionais completos vem logo depois dos dados da clínica");
        r.Passos.Should().OnlyContain(p => p.Situacao != SituacaoDoPasso.NaoLido, "a prévia tem todos os cadastros de Cadastros");
    }

    [Fact]
    public void D052_pix_e_nfse_pendentes_sao_passos_falta_e_a_clinica_nao_fica_pronta()
    {
        var pronta = new FatosDaClinica([], 2, 0, 1, 0, 5, true, [], 1);
        RoteiroDaPrimeiraConfiguracao.Avaliar(pronta).Passos.Should().OnlyContain(p => p.Pronto);
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(pronta with { PixConfigurado = false, NfseConfigurada = false });
        r.Passos.Where(p => !p.Pronto).Select(p => p.Id).Should().Equal(RoteiroDaPrimeiraConfiguracao.Pix, RoteiroDaPrimeiraConfiguracao.Nfse);
        r.Proximo!.Frase.Should().Be("Falta a chave PIX: o recibo sai sem PIX copia e cola.");
        RoteiroDaPrimeiraConfiguracao.Avaliar(pronta with { PixConfigurado = true, NfseConfigurada = true }).Passos.Should().OnlyContain(p => p.Pronto);
    }
}
