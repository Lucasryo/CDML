using System.Text.RegularExpressions;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Recepção v8 (parte B), recursos 2 e 3, sobre o MOTOR de verdade com os dados fictícios da prévia (relógio parado em
/// 12/11/2026): o paciente faltoso (marca, "Ver faltas", regra configurável) e o recibo anual do particular para o IR (total do
/// ano, CPF completo no recibo e mascarado na ficha, linha em branco marcada quando o cadastro não tem o CPF).
/// </summary>
public partial class FaltasEReciboAnualTelaTests : ContextoDasTelas
{
    private Guid Paciente(string nome) => Services.GetRequiredService<RecepcaoDaPrevia>().IdDoPaciente(Services, nome);

    [GeneratedRegex(@"^\d{3}\.\d{3}\.\d{3}-\d{2}$")]
    private static partial Regex CpfCompleto();

    [GeneratedRegex(@"^\*\*\*\.\d{3}\.\d{3}-\*\*$")]
    private static partial Regex CpfMascarado();

    [Fact]
    public async Task Faltoso_pela_regra_padrao_conta_so_a_janela_e_lista_as_ultimas()
    {
        var edson = Paciente("Edson Tavares Quintela");
        var f = await Services.GetRequiredService<IFaltasNaTela>().DoPacienteAsync(edson);

        f.Total.Should().Be(4, "quatro faltas registradas");
        f.NaJanela.Should().Be(3, "a de 14 meses atrás fica fora da janela de 12");
        f.Faltoso.Should().BeTrue("2 faltas em 12 meses já marcam");
        f.Ultimas.Should().HaveCount(4).And.BeInDescendingOrder(x => x.Data);
        f.Ultimas[0].Profissional.Should().Be("Dra. Lívia Moraes");

        var semFalta = await Services.GetRequiredService<IFaltasNaTela>().DoPacienteAsync(Paciente("Rosângela Vilar Pacheco"));
        semFalta.Total.Should().Be(0);
        semFalta.Faltoso.Should().BeFalse();
    }

    [Fact]
    public async Task A_regra_muda_e_a_marca_acompanha()
    {
        var faltas = Services.GetRequiredService<IFaltasNaTela>();
        var r = await faltas.DefinirRegraAsync(4, 12);
        r.Sucesso.Should().BeTrue();
        (await faltas.RegraAsync()).Should().Match<CDML.Aplicacao.Recepcao.Faltas.RegraDoFaltosoNaTela>(x => x.Minimo == 4 && x.Meses == 12 && x.AlteradaPor != null);
        (await faltas.DoPacienteAsync(Paciente("Edson Tavares Quintela"))).Faltoso.Should().BeFalse("3 faltas na janela, a regra agora pede 4");

        var recusa = await faltas.DefinirRegraAsync(0, 12);
        recusa.Sucesso.Should().BeFalse();
        recusa.Campo.Should().Be("minimo");
    }

    [Fact]
    public void A_marca_mostra_o_selo_a_sugestao_e_o_ver_faltas()
    {
        var m = RenderComponent<MarcaDeFaltoso>(p => p.Add(x => x.PacienteId, Paciente("Edson Tavares Quintela")).Add(x => x.Onde, "chegada"));
        Esperar(m, () => m.FindAll("[data-faltoso]").Count == 1);

        m.Find("[data-faltoso]").GetAttribute("data-faltoso").Should().Be("sim");
        m.Find("[data-marca-faltoso]").TextContent.Should().Be("faltou 3 vezes");
        m.Find("[data-confirme-antes]").TextContent.Should().StartWith("Confirme antes");
        NaFila(m, () => m.Find("[data-acao=ver-faltas]").Click());
        Esperar(m, () => m.FindAll("[data-popout-faltas] [data-falta]").Count == 4);
        m.Find("[data-regra-do-faltoso]").TextContent.Should().Contain("2 faltas em 12 meses");

        var sem = RenderComponent<MarcaDeFaltoso>(p => p.Add(x => x.PacienteId, Paciente("Rosângela Vilar Pacheco")));
        Esperar(sem, () => true);
        sem.Markup.Trim().Should().BeEmpty("sem falta, a marca não desenha nada");
    }

    [Fact]
    public async Task Recibo_soma_o_ano_por_profissional_com_cpf_completo_e_cnpj_da_clinica()
    {
        var r = await Services.GetRequiredService<IReciboAnualNaTela>().EmitirAsync(Paciente("Rosângela Vilar Pacheco"), 2026);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var recibo = r.Valor!;
        recibo.Total.Should().Be(350m + 150m + 250m + 280m + 350m, "o desconto de R$ 30 já sai abatido");
        recibo.Pagamentos.Should().HaveCount(5);
        recibo.Profissionais.Select(p => p.Nome).Should().BeEquivalentTo(["Dra. Lívia Moraes", "Dr. Caio Bittencourt", "Dra. Teresa Aguiar"]);
        recibo.Profissionais.Single(p => p.Nome == "Dra. Lívia Moraes").Should().Match<CDML.Aplicacao.Recepcao.Recibos.ProfissionalNoRecibo>(p => p.Total == 850m && p.Registro == "CRM 100201/SP");
        recibo.Profissionais.Should().OnlyContain(p => p.Cpf == null, "o cadastro da prévia não tem o CPF dos profissionais: linha em branco, nunca um palpite");
        recibo.MesmaPessoa.Should().BeTrue();
        recibo.Pagador.Cpf.Should().MatchRegex(CpfCompleto(), "no recibo o CPF vai completo");
        recibo.Cnpj.Should().Be("00.123.456/0001-49");

        var outroAno = await Services.GetRequiredService<IReciboAnualNaTela>().EmitirAsync(Paciente("Rosângela Vilar Pacheco"), 2025);
        outroAno.Valor!.Vazio.Should().BeTrue();
    }

    [Fact]
    public async Task Menor_tem_pagador_e_beneficiario_cada_um_com_o_cpf()
    {
        var r = (await Services.GetRequiredService<IReciboAnualNaTela>().EmitirAsync(Paciente("Davi Quintela Barros"), 2026)).Valor!;

        r.MesmaPessoa.Should().BeFalse();
        r.Pagador.Nome.Should().Be("Lúcia Quintela Barros");
        r.Pagador.Cpf.Should().MatchRegex(CpfCompleto());
        r.Beneficiario!.Nome.Should().Be("Davi Quintela Barros");
        r.Beneficiario.Cpf.Should().MatchRegex(CpfCompleto());
        r.Total.Should().Be(500m);
    }

    [Fact]
    public void No_recibo_impresso_o_cpf_vai_completo_e_o_que_falta_fica_marcado_e_na_ficha_fica_mascarado()
    {
        var id = Paciente("Rosângela Vilar Pacheco");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/pacientes/{id}/recibo-ir?ano=2026");
        var tela = RenderComponent<TelaDoReciboAnual>(p => p.Add(x => x.Id, id));
        Esperar(tela, () => tela.FindAll("[data-recibo-ir]").Count == 1);

        tela.Find("[data-cpf-pagador]").TextContent.Should().MatchRegex(CpfCompleto(), "o recibo impresso não mascara o CPF");
        tela.FindAll("[data-cpf-profissional] [data-em-branco]").Should().HaveCount(3).And.OnlyContain(e => e.TextContent == "CPF do profissional não cadastrado");
        tela.Find("[data-cnpj]").TextContent.Should().Be("00.123.456/0001-49");
        tela.FindAll("[data-pagamento]").Should().HaveCount(5);

        // Na tela (a ficha do paciente), o mesmo CPF continua mascarado.
        var cpf = tela.Find("[data-cpf-pagador]").TextContent;
        ServicoDoBalcao.CpfMascarado(cpf).Should().MatchRegex(CpfMascarado());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/pacientes?paciente={id}");
        var ficha = RenderComponent<Pacientes>();
        Esperar(ficha, () => ficha.FindAll("[data-ficha] [data-cpf-mascarado]").Count == 1);
        var naFicha = ficha.Find("[data-ficha] [data-cpf-mascarado]").TextContent;
        naFicha.Should().MatchRegex(CpfMascarado()).And.NotBe(cpf);
        ficha.Markup.Should().NotContain(cpf, "o CPF completo não aparece na ficha");
        ficha.FindAll("[data-acao=recibo-ir]").Should().ContainSingle("a ficha leva ao recibo para IR");
    }
}
