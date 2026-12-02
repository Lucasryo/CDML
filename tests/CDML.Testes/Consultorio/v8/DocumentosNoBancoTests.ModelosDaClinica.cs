using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Acesso;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio.v8;

/// <summary>
/// v105 (dono, 02/12/2026: "Vi que tem 'Meus modelos' mas não encontrei a parte de criar modelos"): os modelos de documento DA
/// CLÍNICA no PostgreSQL de verdade, com o relógio parado em 12/11/2026, 10h. A gestão cria e edita; todo profissional usa, depois
/// dos próprios, e não mexe; o documento nasce do modelo da clínica; a chave sai do texto; arquivar tira de todos. Dados fictícios.
/// </summary>
public partial class DocumentosNoBancoTests
{
    /// <summary>O Gerente de partida (sem ser profissional): vê o consultório de todos e cuida dos modelos da clínica.</summary>
    private static void GestaoDosModelos(Cenario c) =>
        c.A.Usuario.Entrar("Renata Gerente", [PermissoesDoConsultorio.VerTodos, PermissoesDoConsultorio.ModelosDaClinica], Guid.NewGuid());

    [FatoComBanco]
    public async Task A_gestao_cria_o_modelo_da_clinica_e_todo_profissional_usa_depois_dos_dele_sem_poder_mexer()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await AtendimentoAsync(c, 14);
        (await Atos(a).SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Laudo, "Meu laudo", "Laudo da Dra. Ana."))).Sucesso.Should().BeTrue();

        GestaoDosModelos(c);
        var vazia = await Leituras(a).ModelosAsync();
        (vazia.Ligado, vazia.CuidaDaClinica, vazia.Textos.Count).Should().Be((false, true, 0), "a gestão vê só os da clínica, e ainda não há nenhum");
        var laudo = await Atos(a).SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Laudo, "Laudo de lombalgia",
            "Paciente {paciente} com lombalgia mecânica, sem sinais de alarme.", DaClinica: true));
        laudo.Sucesso.Should().BeTrue(laudo.Mensagem);
        var atestado = await Atos(a).SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Atestado, "Repouso", "Repouso relativo.", DaClinica: true));
        atestado.Sucesso.Should().BeTrue(atestado.Mensagem);
        (await Atos(a).SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.FraseDaEvolucao, "Frase", "Sem queixas.", DaClinica: true)))
            .Mensagem.Should().Contain("para que documento", "a frase e o modelo da evolução são de cada médico");
        var daGestao = (await Leituras(a).ModelosAsync()).Textos;
        daGestao.Should().OnlyContain(t => t.DaClinica && t.Compartilhado).And.HaveCount(2);
        daGestao.Single(t => t.Tipo == TipoDeModeloDeTexto.Laudo).Texto.Should().NotContain("{paciente}", "modelo é texto puro: os dados saem no cabeçalho");

        Dra(c);
        var dela = await Leituras(a).ModelosAsync();
        (dela.Ligado, dela.CuidaDaClinica).Should().Be((true, false));
        dela.Textos.Where(t => t.Tipo == TipoDeModeloDeTexto.Laudo).Select(t => (t.Nome, t.DaClinica)).Should()
            .Equal([("Meu laudo", false), ("Laudo de lombalgia", true)], "os dela primeiro, depois os da clínica");
        (await Leituras(a).ExtrasAsync(id))!.TextosDe(TipoDeModeloDeTexto.Atestado).Single().DaClinica.Should().BeTrue("no atendimento também");

        // O documento nasce do modelo da clínica.
        var doc = await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, ModeloId: laudo.Valor));
        doc.Sucesso.Should().BeTrue(doc.Mensagem);
        doc.Valor!.Texto.Should().StartWith("Paciente").And.Contain("lombalgia mecânica");

        // Só do mesmo tipo: o laudo da clínica não vira encaminhamento (Qualidade, v105).
        (await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento, Especialidade: "Ortopedia", ModeloId: laudo.Valor)))
            .Mensagem.Should().Contain("não serve para este documento");

        // O médico não edita nem arquiva o da clínica.
        var editar = await Atos(a).SalvarTextoAsync(laudo.Valor, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Laudo, "Meu", "Outro texto.", DaClinica: true));
        (editar.Sucesso, editar.Motivo).Should().Be((false, MotivoDaFalha.SemPermissao));
        (await Atos(a).ArquivarTextoAsync(laudo.Valor)).Sucesso.Should().BeFalse("o da clínica não é dela");

        GestaoDosModelos(c);
        (await Atos(a).SalvarTextoAsync(laudo.Valor, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Laudo, "Laudo de lombalgia (revisto)", "Texto revisto.", DaClinica: true))).Sucesso.Should().BeTrue();
        (await Atos(a).ArquivarTextoAsync(atestado.Valor)).Sucesso.Should().BeTrue();
        Dra(c);
        (await Leituras(a).ModelosAsync()).Textos.Where(t => t.DaClinica).Select(t => t.Nome).Should().Equal("Laudo de lombalgia (revisto)");

        // A tela parada ainda mostra o arquivado: emitir dele é recusado, e nada se grava.
        GestaoDosModelos(c);
        (await Atos(a).ArquivarTextoAsync(laudo.Valor)).Sucesso.Should().BeTrue();
        Dra(c);
        var antes = await a.Banco().Set<DocumentoClinico>().CountAsync();
        (await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, ModeloId: laudo.Valor))).Mensagem.Should().Contain("arquivado");
        (await a.Banco().Set<DocumentoClinico>().CountAsync()).Should().Be(antes);

        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Acao == "consultorio.modelo-da-clinica").Select(r => r.Resumo).ToListAsync();
        trilha.Should().HaveCount(5).And.Contain(r => r.Contains("criado", StringComparison.Ordinal)).And.Contain(r => r.Contains("arquivado", StringComparison.Ordinal));
    }

    [FatoComBanco]
    public async Task Sem_a_permissao_ninguem_cria_modelo_da_clinica_e_a_recepcao_nao_le_os_modelos()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Dra(c);
        var r = await Atos(a).SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Receita, "Analgesia", "Dipirona 500 mg", DaClinica: true));
        (r.Sucesso, r.Motivo).Should().Be((false, MotivoDaFalha.SemPermissao));
        (await a.Banco().Set<ModeloDaClinica>().CountAsync()).Should().Be(0);

        Recepcao(c);
        var lidos = await Leituras(a).ModelosAsync();
        (lidos.Ligado, lidos.CuidaDaClinica, lidos.Textos.Count).Should().Be((false, false, 0));

        // O Gerente de partida recebe a permissão sozinho (operação); o Profissional não.
        var catalogo = new CatalogoDePermissoes(CatalogoDePermissoes.AssembliesDoSistema().Concat([typeof(PerfisDoSistema).Assembly, typeof(Perfil).Assembly]).Distinct());
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, catalogo).Should().Contain(PermissoesDoConsultorio.ModelosDaClinica);
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Profissional, catalogo).Should().NotContain(PermissoesDoConsultorio.ModelosDaClinica);
    }
}
