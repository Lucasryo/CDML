using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.RecepcaoV8A;

/// <summary>
/// A recepção v8 (parte A) sobre a prévia (o motor de verdade sobre dados fictícios em memória; hoje é 12/11/2026, 10h): a senha
/// emitida e chamada no painel da TV, o orçamento com a tabela do particular, a foto do paciente, o responsável na declaração e
/// a espera do dia na Recepção do dia.
/// </summary>
public class RecepcaoV8ATelaTests : ContextoDasTelas
{
    private IRecepcaoV8ANaTela Servico => Services.GetRequiredService<IRecepcaoV8ANaTela>();

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private IRenderedComponent<T> Abrir<T>(Func<IRenderedComponent<T>, bool> pronto, Action<ComponentParameterCollectionBuilder<T>>? p = null)
        where T : IComponent
    {
        var t = p is null ? RenderComponent<T>() : RenderComponent(p);
        Esperar(t, () => pronto(t));
        return t;
    }

    [Fact]
    public void Emitir_senha_imprime_e_a_fila_mostra_a_senha_na_ordem()
    {
        var t = Abrir<Senhas>(x => x.FindAll("[data-numero=aguardando]").Count > 0 || x.FindAll("[data-acao=emitir-senha]").Count > 0);
        t.Find("h1").TextContent.Should().Be("Senhas");
        NaFila(t, () => t.Find("[data-acao=emitir-senha]").Click());
        NaFila(t, () => t.Find("#se-nome").Input("Bruna Exemplo Lima"));
        NaFila(t, () => t.Find("form.senha-form").Submit());
        t.WaitForAssertion(() => Nav.Uri.Should().Contain("/recepcao/senhas/").And.EndWith("/imprimir"), TimeSpan.FromSeconds(5));

        var id = Guid.Parse(Nav.Uri.Split('/')[^2]);
        var papel = Abrir<SenhaImpressa>(x => x.FindAll("[data-senha-impressa]").Count > 0, p => p.Add(a => a.Id, id));
        papel.Find(".papel-termico__numero").TextContent.Should().MatchRegex("^[0-9]{3}$");
        papel.Find(".papel-termico__nome").TextContent.Should().Be("Bruna", "no papel, só o primeiro nome");
    }

    [Fact]
    public async Task Chamar_a_senha_poe_senha_nome_e_sala_no_painel_da_TV()
    {
        var emitida = await Servico.EmitirSenhaAsync("Caio Exemplo Reis", null, true);
        emitida.Resultado.Ok.Should().BeTrue(emitida.Resultado.Mensagem);
        var fila = await Servico.SenhasAsync();
        fila.Senhas[0].Codigo.Should().StartWith("P", "a preferencial vai na frente");
        var sala = fila.Salas[0];
        (await Servico.ChamarSenhaAsync(emitida.Senha!.Id, sala)).Ok.Should().BeTrue();

        var tv = Abrir<PainelDeChamadaTv>(x => x.FindAll("[data-ultima]").Count > 0);
        tv.Find("[data-nome]").TextContent.Should().Be($"Senha {emitida.Senha.Codigo} · Caio R.", "LGPD: primeiro nome e inicial");
        tv.Find("[data-sala]").TextContent.Should().Contain(sala);
    }

    [Fact]
    public async Task Orcamento_com_itens_da_tabela_desconto_validade_e_impressao()
    {
        var precos = (await Services.GetRequiredService<ITabelaDoParticularNaTela>().LerAsync()).Precos.Where(p => p.Vigente).Take(2).ToList();
        precos.Should().NotBeEmpty("a prévia tem a tabela do particular");
        var r = await Servico.CriarOrcamentoAsync(new NovoOrcamento(null, "Paciente Fictício do Orçamento", null,
            precos.Select(p => new ItemInformado(p.PrecoId, p.Descricao, 1, p.Valor)).ToList(), 10m, new DateOnly(2026, 11, 27), null));
        r.Ok.Should().BeTrue(r.Mensagem);

        var t = Abrir<Orcamentos>(x => x.FindAll("tr[data-linha]").Count > 0);
        t.Find("tr[data-linha]").TextContent.Should().Contain("Paciente Fictício do Orçamento").And.Contain(Formato.Dinheiro(precos.Sum(p => p.Valor) - 10m));

        // Telas grandes: a linha abre o detalhe no pop-out grande, itens à esquerda e a conversão à direita, ações no rodapé.
        var linha = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains("Paciente Fictício do Orçamento", StringComparison.Ordinal));
        NaFila(t, () => linha.Click());
        Esperar(t, () => t.FindAll("[data-coluna=itens] [data-itens-do-orcamento] li").Count == precos.Count);
        t.FindAll("[data-coluna=converter] [data-sem-cadastro]").Should().ContainSingle("sem paciente do cadastro, a tela diz por que não converte");
        t.FindAll(".flutua__pe [data-acao=imprimir-orcamento]").Should().ContainSingle();
        t.FindAll(".flutua__pe .botao--principal").Should().BeEmpty("sem cadastro não há conversão: nada é principal");

        var papel = Abrir<OrcamentoImpresso>(x => x.FindAll("[data-orcamento-impresso]").Count > 0, p => p.Add(a => a.Id, r.Id!.Value));
        papel.Find("[data-total]").TextContent.Should().Be(Formato.Dinheiro(precos.Sum(p => p.Valor) - 10m));
        papel.Markup.Should().Contain("27/11/2026");

        var recusa = await Servico.CriarOrcamentoAsync(new NovoOrcamento(null, "Outro Fictício", null, [new ItemInformado(precos[0].PrecoId, precos[0].Descricao, 1, precos[0].Valor)],
            precos[0].Valor + 1, new DateOnly(2026, 11, 27), null));
        recusa.Ok.Should().BeFalse();
        recusa.Erro("Desconto").Should().Contain("subtotal");
    }

    [Fact]
    public async Task A_foto_tirada_aparece_no_lugar_das_iniciais()
    {
        var paciente = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("a"))[0];
        var t = Abrir<FotoPelaWebcam>(x => x.FindAll("[data-sem-foto]").Count > 0 || x.FindAll("[data-foto-paciente]").Count > 0,
            p => p.Add(a => a.PacienteId, paciente.PacienteId).Add(a => a.Nome, paciente.Nome));
        (await Servico.SalvarFotoAsync(paciente.PacienteId, [0xFF, 0xD8, 0xFF, 0xE0], "image/jpeg")).Ok.Should().BeTrue();
        var com = Abrir<FotoPelaWebcam>(x => x.FindAll("[data-foto-paciente]").Count > 0, p => p.Add(a => a.PacienteId, paciente.PacienteId).Add(a => a.Nome, paciente.Nome));
        com.Find("[data-foto-paciente]").GetAttribute("src").Should().StartWith("data:image/jpeg;base64,");
        (await Servico.SalvarFotoAsync(paciente.PacienteId, [1, 2], "image/gif")).Erro("Foto").Should().NotBeNull();
        t.Dispose();
    }

    [Fact]
    public void A_recepcao_do_dia_mostra_a_espera_media_e_a_maior_espera_contra_o_limite()
    {
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("[data-espera-do-dia]").Count > 0);
        t.Find("[data-espera-media]").TextContent.Should().MatchRegex("^([0-9]+ min|—)$");
        t.Find("[data-maior-espera]").TextContent.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task O_responsavel_do_cadastro_aparece_na_chegada()
    {
        var pacientes = Services.GetRequiredService<IPacientesNaTela>();
        var r = await pacientes.PreCadastrarAsync(new DadosDoPreCadastro("Theo Exemplo Moura", new DateOnly(2018, 3, 4), "21999990000", "Marta Exemplo Moura", false, null));
        r.Ok.Should().BeTrue(r.Mensagem);
        var t = Abrir<PacienteNaChegada>(x => x.FindAll("[data-responsavel]").Count > 0, p => p.Add(a => a.PacienteId, r.Id!.Value).Add(a => a.Nome, "Theo Exemplo Moura"));
        t.Find("[data-responsavel]").TextContent.Should().Contain("Responsável").And.Contain("Marta Exemplo Moura");
    }
}
