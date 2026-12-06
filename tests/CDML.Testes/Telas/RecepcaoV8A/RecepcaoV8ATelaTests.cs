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
/// A recepção v8 (parte A) sobre a prévia (o motor de verdade sobre dados fictícios em memória; hoje é 12/11/2026, 10h): o orçamento com a tabela do particular, a foto do paciente, o responsável na declaração e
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
    public async Task Sair_da_tela_com_a_camera_aberta_nao_quebra_quando_o_circuito_ja_saiu()
    {
        // v114 (levantamento de uso real, 03/12): "JavaScript interop calls cannot be issued at this time" no DisposeAsync.
        var paciente = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("a"))[0];
        var fechar = JSInterop.SetupVoid("cdmlWebcam.fechar", _ => true);
        fechar.SetException(new InvalidOperationException("JavaScript interop calls cannot be issued at this time."));

        var semAbrir = Abrir<FotoPelaWebcam>(x => x.FindAll("[data-acao=tirar-foto]").Count > 0,
            p => p.Add(a => a.PacienteId, paciente.PacienteId).Add(a => a.Nome, paciente.Nome));
        await semAbrir.Instance.DisposeAsync();
        fechar.Invocations.Should().BeEmpty("a câmera nunca foi pedida: nada a desligar no navegador");

        var aberta = Abrir<FotoPelaWebcam>(x => x.FindAll("[data-acao=tirar-foto]").Count > 0,
            p => p.Add(a => a.PacienteId, paciente.PacienteId).Add(a => a.Nome, paciente.Nome));
        aberta.Find("[data-acao=tirar-foto]").Click();
        Esperar(aberta, () => JSInterop.Invocations.Any(i => i.Identifier == "cdmlWebcam.abrir"));
        var sair = async () => await aberta.Instance.DisposeAsync();
        await sair.Should().NotThrowAsync("o circuito saindo não tem câmera a desligar");
        fechar.Invocations.Should().HaveCount(1);
        await sair.Should().NotThrowAsync();
        fechar.Invocations.Should().HaveCount(1, "o segundo descarte não chama o navegador de novo");
    }

    [Fact]
    public void A_mesa_do_dia_mostra_a_espera_media_e_a_maior_espera_contra_o_limite()
    {
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("recepcao/mesa");   // saiu da lista do dia (26/11/2026)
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

    [Fact]
    public async Task O_pre_cadastro_mostra_todos_os_campos_errados_de_uma_vez()
    {
        var pacientes = Services.GetRequiredService<IPacientesNaTela>();
        var r = await pacientes.PreCadastrarAsync(new DadosDoPreCadastro(null, null, "1", null, false, null));
        r.Ok.Should().BeFalse();
        r.Erros.Keys.Should().Contain(["Nome", "Nascimento", "Telefone"], "o balcão corrige tudo num clique, não um campo por vez");
    }

    [Fact]
    public async Task B38_a_recepcao_ve_os_precos_do_orcamento_sem_a_permissao_de_configurar_a_tabela()
    {
        Services.AddScoped<CDML.Aplicacao.Portas.IUsuarioAtual>(_ => new SoRecepcao());
        var precos = await Services.GetRequiredService<IRecepcaoV8ANaTela>().PrecosDoOrcamentoAsync();
        precos.Should().NotBeEmpty("a recepção faz o orçamento com a tabela do particular de hoje");
        precos.Should().OnlyContain(p => p.Vigente);
    }

    private sealed class SoRecepcao : CDML.Aplicacao.Portas.IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Recepção Fictícia";
        public bool Pode(string permissao) => permissao is CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.Ver or CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.Agendar;
    }
}
