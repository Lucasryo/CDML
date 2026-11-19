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
    public void Clinica_configurada_esta_pronta_para_abrir_com_os_sete_passos_na_ordem()
    {
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo);
        r.Passos.Select(p => p.Id).Should().Equal("clinica", "profissionais", "salas", "agenda", "particular", "pagamento", "usuarios");
        r.ProntoParaAbrir.Should().BeTrue();
        r.Proximo.Should().BeNull();
        r.Prontos.Should().Be(7);
    }

    [Fact]
    public void Clinica_nova_comeca_pelos_dados_da_clinica_e_cada_passo_diz_o_que_falta()
    {
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(Nada);
        r.Prontos.Should().Be(0);
        r.Proximo!.Id.Should().Be("clinica");
        r.Passos[0].Frase.Should().Be("Falta o nome da clínica, a razão social, o CNPJ, o endereço e o telefone.");
        r.Passos.Single(p => p.Id == "agenda").Frase.Should().Be("A grade vem depois do primeiro profissional.");
        r.Passos.Single(p => p.Id == "pagamento").Should().Match<PassoDaConfiguracao>(p =>
            p.Endereco == "configuracao/cadastros" && p.Frase == "Falta a conta do caixa, a conta do PIX, a conta dos cartões e a categoria da receita.");
        r.Passos.Single(p => p.Id == "usuarios").Frase.Should().Contain("Convide a equipe");
    }

    [Fact]
    public void Profissional_sem_conselho_ou_sem_grade_segura_o_passo()
    {
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { ProfissionaisSemConselhoOuEspecialidade = 1, ProfissionaisSemGrade = 2 });
        r.Passos.Single(p => p.Id == "profissionais").Should().Match<PassoDaConfiguracao>(p => !p.Pronto && p.Frase == "1 profissional sem conselho ou especialidade.");
        r.Passos.Single(p => p.Id == "agenda").Should().Match<PassoDaConfiguracao>(p => !p.Pronto && p.Frase == "2 profissionais sem grade de horários.");
        r.Proximo!.Id.Should().Be("profissionais");
    }

    [Fact]
    public void Com_a_conta_do_caixa_o_que_falta_do_pagamento_se_resolve_na_tabela_do_particular()
    {
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { FormasDoBalcaoQueFaltam = ["a conta do PIX"] });
        r.Passos.Single(p => p.Id == "pagamento").Should().Match<PassoDaConfiguracao>(p => p.Endereco == "configuracao/particular" && p.Frase == "Falta a conta do PIX.");
    }

    [Fact]
    public void Nao_lido_nunca_parece_pronto_nem_vazio()
    {
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(new FatosDaClinica(null, null, null, null, null, null, null, null, null));
        r.Passos.Should().OnlyContain(p => p.Situacao == SituacaoDoPasso.NaoLido);
        r.ProntoParaAbrir.Should().BeFalse();
        r.Passos.Single(p => p.Id == "usuarios").Frase.Should().Contain("Master");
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
    public void Trilha_espera_a_pessoa_no_que_falta_e_so_oferece_configurar_quando_ela_abre_a_tela()
    {
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { SalasAtivas = 0, OutrosUsuariosAtivos = 0 });
        var t = TrilhaDaPrimeiraConfiguracao.Montar(r, href => href != "acessos");
        t.Concluidas.Should().Be(5);
        t.Contexto.Should().Be("5 de 7 prontos");
        t.Etapas.Single(e => e.Id == "salas").Should().Match<EtapaDaTrilha>(e => e.Estado == EstadoDaEtapa.Espera && e.Acao != null && e.Selo == "Falta");
        t.Etapas.Single(e => e.Id == "usuarios").Acao.Should().BeNull("sem permissão de abrir Usuários e acessos, nada de botão que leva a 'sem permissão'");
        t.Etapas.Count(e => e.Acao is not null).Should().Be(1, "só o próximo passo leva o Configurar: uma ação principal por vista");
        t.Etapas.Should().NotContain(e => e.Estado == EstadoDaEtapa.Atual, "nada roda sozinho: nenhum arco girando");
    }

    private sealed class RoteiroFixo(Func<RoteiroAvaliado> ler) : IPrimeiraConfiguracao
    {
        public Task<RoteiroAvaliado> AvaliarAsync(CancellationToken ct = default) => Task.FromResult(ler());
    }

    [Fact]
    public void Tela_mostra_a_trilha_e_so_o_proximo_passo_tem_a_acao_principal()
    {
        Services.AddScoped<IPrimeiraConfiguracao>(_ => new RoteiroFixo(() => RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo with { PrecosVigentes = 0 })));
        var tela = RenderComponent<PrimeiraConfiguracao>();
        Esperar(tela, () => tela.FindAll("[data-roteiro]").Count == 1);
        tela.FindAll(".etapa").Should().HaveCount(7);
        tela.Find("[data-progresso]").TextContent.Should().Contain("6 de 7 prontos");
        tela.FindAll(".botao--principal").Should().ContainSingle("uma ação principal: o Configurar do próximo passo");
        tela.FindAll("[data-acao-trilha]").Should().ContainSingle().Which.TextContent.Should().Be("Configurar");
        tela.FindAll(".etapa").Single(e => e.QuerySelector("[data-acao-trilha]") is not null).TextContent.Should().Contain("Tabela do particular");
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
    public async Task Sobre_a_previa_le_os_sete_passos_sem_falhar()
    {
        var servico = Services.GetRequiredService<IPrimeiraConfiguracao>();
        var r = await servico.AvaliarAsync();
        r.Passos.Should().HaveCount(7);
        r.Passos.Where(p => p.Id != "usuarios").Should().OnlyContain(p => p.Situacao != SituacaoDoPasso.NaoLido, "a prévia tem todos os cadastros de Cadastros");
    }
}
