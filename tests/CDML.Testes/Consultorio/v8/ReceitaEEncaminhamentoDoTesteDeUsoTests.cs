using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Telas;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Consultorio.Documentos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Consultorio.v8;

/// <summary>
/// Teste de uso do Médico (01/12/2026). M1: o item da busca ("Dipirona 500 mg comprimido — ") sem a posologia não sai na receita, em
/// nenhuma porta (atendimento, documentos, sem atendimento), e o atendimento avisa antes de perguntar. Encaminhamento: o texto que já
/// começa com "Encaminho" não ganha o "Encaminho para …" automático na folha.
/// </summary>
public class ReceitaEEncaminhamentoDoTesteDeUsoTests : ContextoDasTelas
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Autor Dra = new(Guid.NewGuid(), "Dra. Exemplo Consultório");

    public ReceitaEEncaminhamentoDoTesteDeUsoTests() => VerComoProfissional();

    private static AtendimentoClinico Aberto()
    {
        var a = Agendamento.Marcar(Guid.NewGuid(), Guid.NewGuid(), Hoje, new TimeOnly(10, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, Dra, Agora);
        a.RegistrarChegada(Hoje, Dra, Agora);
        return AtendimentoClinico.Abrir(a, Hoje, Dra, Agora);
    }

    private async Task<Guid> AtendimentoAbertoAsync()
    {
        var consultorio = Services.GetRequiredService<IConsultorioNaTela>();
        var linha = (await consultorio.FilaAsync()).Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await consultorio.IniciarAsync(linha.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);
        return r.Id!.Value;
    }

    [Fact]
    public void Item_sem_posologia_nao_sai_em_nenhuma_receita_e_o_escrito_a_mao_passa()
    {
        Prescricao.FaltaPosologia(["Dipirona 500 mg comprimido — ", "Amoxicilina 500 mg — 1 cápsula de 8/8 h por 7 dias"]).Should()
            .Be("Falta a posologia de: Dipirona 500 mg comprimido. Escreva depois do travessão como tomar (dose, intervalo e por quantos dias).");

        var naReceita = () => Prescricao.Emitir(Aberto(), ["Dipirona 500 mg comprimido —"], null, Dra, Agora);
        naReceita.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "itens" && e.Message.Contains("Dipirona 500 mg comprimido", StringComparison.Ordinal));
        var noDocumento = () => DocumentoClinico.Emitir(Aberto(), TipoDeDocumentoClinico.ReceitaDeControleEspecial, null, null, null, null, false,
            ["Sertralina 50 mg — "], null, Hoje, Dra, Agora);
        noDocumento.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "itens" && e.Message.StartsWith("Falta a posologia", StringComparison.Ordinal));

        // Controle: com a posologia, ou escrito à mão sem travessão, sai.
        Prescricao.Emitir(Aberto(), ["Dipirona 500 mg comprimido — 1 de 6/6 h se dor, por 3 dias", "Paracetamol 750 mg 1 de 8/8 h"], null, Dra, Agora)
            .Itens.Should().HaveCount(2);
    }

    [Fact]
    public async Task No_atendimento_a_receita_sem_posologia_avisa_no_campo_e_nao_emite()
    {
        var id = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-acao=gerar-receita]").Count == 1);
        NaFila(t, () => t.Find("#at-itens").Input("Dipirona 500 mg comprimido — "));
        ResponderSimATudo();
        NaFila(t, () => t.Find("[data-acao=gerar-receita]").Click());

        Esperar(t, () => t.FindAll("[data-erro-campo]").Any(e => e.TextContent.Contains("Falta a posologia de: Dipirona", StringComparison.Ordinal)));
        var receitas = (await Services.GetRequiredService<IConsultorioNaTela>().AtendimentoAsync(id))!.Prescricoes;
        receitas.Should().BeEmpty("sem posologia, a receita não foi emitida");
    }

    [Fact]
    public async Task Encaminhamento_que_ja_comeca_com_Encaminho_nao_repete_o_destino_na_folha()
    {
        var id = await AtendimentoAbertoAsync();
        var documentos = Services.GetRequiredService<IDocumentosNaTela>();
        var comEncaminho = await documentos.EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento, Especialidade: "Dermatologia",
            Texto: "Encaminho a paciente para avaliação de lesão pigmentada no dorso."));
        comEncaminho.Resultado.Ok.Should().BeTrue(comEncaminho.Resultado.Mensagem);
        var semEncaminho = await documentos.EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento, Especialidade: "Dermatologia",
            Texto: "Lesão pigmentada no dorso, para avaliação."));
        semEncaminho.Resultado.Ok.Should().BeTrue(semEncaminho.Resultado.Mensagem);

        var folha = RenderComponent<ImpressaoDoDocumento>(p => p.Add(a => a.Id, comEncaminho.Documento!.Id));
        Esperar(folha, () => folha.FindAll("[data-documento]").Count > 0);
        folha.FindAll("[data-destino]").Should().BeEmpty("o texto do médico já diz \"Encaminho\"");
        System.Text.RegularExpressions.Regex.Matches(folha.Find("[data-documento]").TextContent, "Encaminho ").Count.Should().Be(1);

        // Controle: sem "Encaminho" no texto, a folha abre com "Encaminho para Dermatologia."
        var outra = RenderComponent<ImpressaoDoDocumento>(p => p.Add(a => a.Id, semEncaminho.Documento!.Id));
        Esperar(outra, () => outra.FindAll("[data-documento]").Count > 0);
        outra.Find("[data-destino]").TextContent.Should().Be("Encaminho para Dermatologia.");
    }
}
