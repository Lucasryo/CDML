using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Acesso;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recursos;

/// <summary>
/// v111, "O que há de novo", num PostgreSQL de verdade: a marca de visto é por pessoa e por versão, repetir não quebra (o índice
/// único segura duas abas), e o recurso desligado em Configuração › Recursos sai da lista de novidades.
/// </summary>
public class NovidadesVistasNoBancoTests
{
    private sealed class Ninguem : IUsuarioAtual
    {
        public Guid? Id => null;
        public string Nome => "Tarefa sem pessoa";
        public bool Pode(string permissao) => false;
    }

    [FatoComBanco]
    public async Task Visto_e_por_pessoa_e_por_versao_e_marcar_de_novo_nao_muda_nada()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 12, 4));
        var ana = Guid.NewGuid();
        var bia = Guid.NewGuid();
        a.Usuario.Entrar("Ana Fictícia", [], ana);
        (await a.Servico<IServicoDeNovidades>().JaViuAsync("v111")).Should().BeFalse("ninguém marcou ainda");

        (await a.Servico<IServicoDeNovidades>().MarcarVistaAsync("v111")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeNovidades>().MarcarVistaAsync("v111")).Sucesso.Should().BeTrue("o segundo clique não quebra");
        (await a.Servico<IServicoDeNovidades>().JaViuAsync("v111")).Should().BeTrue();
        (await a.Servico<IServicoDeNovidades>().JaViuAsync("v112")).Should().BeFalse("prova negativa: a versão seguinte volta a avisar");
        (await a.Banco().Set<NovidadeVista>().CountAsync(n => n.UsuarioId == ana)).Should().Be(1, "uma linha por pessoa e versão");

        a.Usuario.Entrar("Bia Fictícia", [], bia);
        (await a.Servico<IServicoDeNovidades>().JaViuAsync("v111")).Should().BeFalse("prova negativa: a marca da Ana não vale para a Bia");
        (await a.Servico<IServicoDeNovidades>().MarcarVistaAsync("  ")).Sucesso.Should().BeFalse("versão em branco não grava");
        (await a.Servico<IServicoDeNovidades>().MarcarVistaAsync(new string('v', NovidadeVista.VersaoMaxima + 1))).Sucesso.Should().BeFalse();
        (await a.Banco().Set<NovidadeVista>().CountAsync()).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Duas_abas_marcando_ao_mesmo_tempo_gravam_uma_linha_so_e_nenhuma_falha()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 12, 4));
        var ana = Guid.NewGuid();
        a.Usuario.Entrar("Ana Fictícia", [], ana);
        // Cada chamada num escopo próprio (uma conexão cada), como duas abas. Prova negativa: sem o índice único e o tratamento do
        // repetido, ficariam várias linhas ou uma das chamadas lançaria exceção.
        var servicos = Enumerable.Range(0, 6).Select(_ => a.Servico<IServicoDeNovidades>()).ToList();
        var respostas = await Task.WhenAll(servicos.Select(s => s.MarcarVistaAsync("v111")));
        respostas.Should().OnlyContain(r => r.Sucesso);
        (await a.Banco().Set<NovidadeVista>().CountAsync(n => n.UsuarioId == ana && n.Versao == "v111")).Should().Be(1);
    }

    [Fact]
    public async Task Quem_nao_tem_identidade_conta_como_visto_e_nada_grava()
    {
        // Sem Id (tarefa em segundo plano): nem chega ao banco (os dados são nulos de propósito: tocar neles derrubaria o teste).
        var servico = new ServicoDeNovidades(null!, new Ninguem(), new CDML.Testes.Telas.RelogioParado());
        (await servico.JaViuAsync("v111")).Should().BeTrue();
        (await servico.MarcarVistaAsync("v111")).Sucesso.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Recurso_desligado_pela_clinica_sai_das_novidades_e_leva_junto_o_que_depende_dele()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 12, 4));
        a.Usuario.Entrar("Renata Gestora Fictícia", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoAcesso.ConfigurarRecursos]);
        var admin = a.Servico<IAdministracaoDeRecursos>();
        async Task<List<string>> NovidadesAsync()
        {
            var desligados = await a.Servico<IServicoDeRecursos>().DesligadosAsync();
            // O catálogo como era na v111: a rodada seguinte (v113 em diante) traz as novidades dela, e esta prova é da regra do desligar.
            var ateV111 = CatalogoDeRecursos.Todos.Where(d => NovidadesDaVersao.Numero(d.NovoDesde) is not > 111).ToList();
            return NovidadesDaVersao.Para(ateV111, desligados, MenuDoSistema.Grupos, _ => true).Select(n => n.Chave).ToList();
        }

        (await NovidadesAsync()).Should().Contain([RecursosDaGestaoV111.QuemChamarDeVolta, RecursosDaGestaoV111.FolhaDeAtalhos]);

        // Desligar a função nova tira só ela.
        (await admin.MudarAsync(new MudancaPedida(RecursosDaGestaoV111.FolhaDeAtalhos, EscopoDoRecurso.Ambiente, "Production", false, "Teste fictício"))).Sucesso.Should().BeTrue();
        (await NovidadesAsync()).Should().NotContain(RecursosDaGestaoV111.FolhaDeAtalhos).And.Contain(RecursosDaGestaoV111.QuemChamarDeVolta);

        // Desligar a tela de que ela depende (Pacientes para voltar) tira a novidade que mora nela.
        (await admin.MudarAsync(new MudancaPedida(CatalogoDeRecursos.Retencao, EscopoDoRecurso.Ambiente, "Production", false, "Teste fictício"))).Sucesso.Should().BeTrue();
        (await NovidadesAsync()).Should().NotContain(RecursosDaGestaoV111.QuemChamarDeVolta);

        // Desligar o próprio "O que há de novo" esvazia a lista.
        (await admin.MudarAsync(new MudancaPedida(RecursosDaGestaoV111.OQueHaDeNovo, EscopoDoRecurso.Ambiente, "Production", false, "Teste fictício"))).Sucesso.Should().BeTrue();
        (await NovidadesAsync()).Should().BeEmpty();
    }
}
