using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Equipe;

/// <summary>
/// O chat da equipe (dono, 21/11/2026: no lugar dos Recados), sobre a prévia (o mesmo ServicoDoChat do real, com a equipe
/// fictícia): o ícone conta as não lidas, a conversa abre e lê, a mensagem sai, o grupo pede nome e gente, a privada é uma só por
/// par, quem não é membro não lê, e os recados antigos ficam só para ler.
/// </summary>
public class ChatDaEquipeTelaTests : ContextoDasTelas
{
    private IChatNaTela Chat => Services.GetRequiredService<IChatNaTela>();

    [Fact]
    public void O_icone_conta_as_nao_lidas_e_a_conversa_aberta_le_e_envia()
    {
        var t = RenderComponent<ChatDaEquipe>();
        Esperar(t, () => t.FindAll("[data-chat-contador]").Count == 1);
        t.Find("[data-chat-contador]").TextContent.Should().Be("1", "a última de Camila Rocha ainda não foi lida");
        t.Find("[data-chat-abrir]").GetAttribute("aria-label").Should().Be("Chat, 1 não lida");

        NaFila(t, () => t.Find("[data-chat-abrir]").Click());
        Esperar(t, () => t.FindAll("[data-conversa]").Count >= 2);
        t.Find("[data-chat]").GetAttribute("role").Should().Be("dialog");
        var camila = t.FindAll("[data-conversa]").First(c => c.TextContent.Contains("Camila Rocha", StringComparison.Ordinal));
        camila.GetAttribute("data-nao-lidas").Should().Be("1", "a conversa com não lida vem primeiro e marcada");

        NaFila(t, () => camila.Click());
        Esperar(t, () => t.FindAll("[data-mensagem]").Count == 2);
        t.FindAll("[data-chat-contador]").Should().BeEmpty("abrir é ler");
        t.FindAll("[data-chat-dia]").Should().NotBeEmpty("o separador de dia");

        NaFila(t, () => t.Find("[data-chat-texto]").Input("Combinado: aviso às 17h50."));
        NaFila(t, () => t.Find("[data-chat-escrever]").Submit());
        Esperar(t, () => t.FindAll("[data-mensagem=minha]").Any(m => m.TextContent.Contains("Combinado: aviso às 17h50.", StringComparison.Ordinal)));
        t.FindAll("[data-mensagem=minha]")[^1].QuerySelector("[data-lida]")!.TextContent.Should().Contain("enviada");
    }

    [Fact]
    public void O_grupo_pede_nome_e_gente_e_abre_criado()
    {
        var t = RenderComponent<ChatDaEquipe>();
        NaFila(t, () => t.Find("[data-chat-abrir]").Click());
        Esperar(t, () => t.FindAll("[data-acao=nova-conversa]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=nova-conversa]").Click());
        Esperar(t, () => t.FindAll("[data-chat-pessoas]").Count == 1);
        NaFila(t, () => t.Find("[data-chat-tipo=grupo]").Click());
        NaFila(t, () => t.Find("[data-acao=criar-grupo]").Click());
        Esperar(t, () => t.Markup.Contains("Dê um nome ao grupo", StringComparison.Ordinal));

        NaFila(t, () => t.Find("#chat-grupo").Input("Plantão de sábado"));
        NaFila(t, () => t.Find("[data-acao=criar-grupo]").Click());
        Esperar(t, () => t.Markup.Contains("Escolha pelo menos uma pessoa", StringComparison.Ordinal));

        NaFila(t, () => t.Find("[data-membro='Joana Exemplo']").Change(true));
        NaFila(t, () => t.Find("[data-acao=criar-grupo]").Click());
        Esperar(t, () => t.FindAll("[data-conversa-aberta]").Count == 1);
        t.Find("[data-conversa-aberta]").TextContent.Should().Be("Plantão de sábado");
        t.FindAll("[data-chat-sem-mensagens]").Should().ContainSingle();
    }

    [Fact]
    public async Task A_privada_e_uma_so_por_par_e_quem_nao_e_membro_nao_le()
    {
        var pessoas = await Chat.PessoasAsync();
        var joana = pessoas.First(p => p.Nome == "Joana Exemplo");
        var primeira = await Chat.ConversaComAsync(joana.UsuarioId);
        var segunda = await Chat.ConversaComAsync(joana.UsuarioId);
        primeira.Ok.Should().BeTrue(primeira.Mensagem);
        segunda.Id.Should().Be(primeira.Id, "a conversa privada entre duas pessoas é uma só");

        (await Chat.AbrirAsync(Guid.NewGuid())).Should().BeNull("conversa de que a pessoa não é membro não abre");
        var vazia = await Chat.EnviarAsync(primeira.Id!.Value, "   ");
        vazia.Ok.Should().BeFalse();
        vazia.Erro("Texto").Should().Be("Escreva a mensagem.");
    }

    [Fact]
    public async Task Os_recados_antigos_viram_uma_conversa_so_de_leitura()
    {
        var internos = Services.GetRequiredService<IRecadosInternosNaTela>();
        var r = await internos.EnviarAsync(new DadosDoRecadoInterno(true, null, "Reunião às 18h", "Na sala 3.", false));
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var antigos = (await Chat.ConversasAsync()).Single(c => c.SoLeitura);
        antigos.Titulo.Should().Be(ServicoDoChat.TituloDosRecadosAntigos);
        var aberta = await Chat.AbrirAsync(antigos.Id);
        aberta!.Mensagens.Should().Contain(m => m.Texto.Contains("Reunião às 18h", StringComparison.Ordinal) && m.Texto.Contains("Na sala 3.", StringComparison.Ordinal));
        (await Chat.EnviarAsync(antigos.Id, "oi")).Ok.Should().BeFalse("os recados antigos são só para ler");
    }

    [Fact]
    public void Quem_esta_digitando_aparece_parado_na_conversa_aberta_e_some_sozinho()
    {
        var t = RenderComponent<ChatDaEquipe>();
        NaFila(t, () => t.Find("[data-chat-abrir]").Click());
        Esperar(t, () => t.FindAll("[data-conversa]").Count >= 2);
        NaFila(t, () => t.FindAll("[data-conversa]").First(c => c.TextContent.Contains("Camila Rocha", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-conversa-aberta]").Count == 1);
        var conversa = Guid.Parse(t.Find("[data-conversa-aberta]").GetAttribute("data-conversa-aberta")!);
        t.Find("[data-chat-texto]").GetAttribute("placeholder").Should().Be("Escreva uma mensagem");

        var canal = Services.GetRequiredService<CanalDoChat>();
        canal.Digitar(conversa, Guid.NewGuid(), "Camila Rocha");
        t.WaitForAssertion(() => t.Find("[data-chat-digitando]").TextContent.Should().Be("Camila Rocha está digitando…"), TimeSpan.FromSeconds(2));
        t.Find("[data-chat-digitando]").GetAttribute("aria-live").Should().Be("polite");
        t.WaitForAssertion(() => t.Find("[data-chat-digitando]").TextContent.Should().BeEmpty("some ~3 s depois da última tecla"), TimeSpan.FromSeconds(6));

        canal.Digitar(Guid.NewGuid(), Guid.NewGuid(), "Outra Pessoa");
        t.Find("[data-chat-digitando]").TextContent.Should().BeEmpty("de outra conversa não aparece aqui");
    }
}
