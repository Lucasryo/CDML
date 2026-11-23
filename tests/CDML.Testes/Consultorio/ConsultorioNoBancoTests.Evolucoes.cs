using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// As evoluções anteriores (dono, 22/11/2026) no banco de verdade: ver e imprimir (o profissional e a recepção com "Ver e imprimir
/// evoluções"), copiar a última para o atendimento de hoje (do mesmo profissional, senão de outro, com o aviso) e os modelos da
/// evolução do médico (os dele e os compartilhados). Toda abertura, impressão e cópia fica em "Quem leu o prontuário".
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static IServicoDasEvolucoes Evolucoes(AmbienteComBanco a) => a.Servico<IServicoDasEvolucoes>();

    /// <summary>Um atendimento da Dra. Ana, do começo ao fim, com a evolução escrita.</summary>
    private static async Task<Guid> AtendidoAsync(Cenario c, int hora, string texto)
    {
        var ag = await ChegouAsync(c, hora);
        Dra(c);
        var id = (await Atos(c.A).IniciarAsync(ag)).Valor;
        (await Atos(c.A).FinalizarAsync(id, Evolucao(texto))).Sucesso.Should().BeTrue();
        return id;
    }

    [FatoComBanco]
    public async Task O_medico_ve_imprime_e_copia_a_ultima_evolucao_e_tudo_fica_em_quem_leu()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var primeira = await AtendidoAsync(c, 11, "Primeira consulta: dor lombar, orientado.");
        var hojeDeNovo = await ChegouAsync(c, 15);
        Dra(c);
        var aberto = (await Atos(a).IniciarAsync(hojeDeNovo)).Valor;

        var lista = await Evolucoes(a).DoPacienteAsync(c.Paciente);
        lista.Sucesso.Should().BeTrue(lista.Mensagem);
        lista.Valor!.Itens.Should().ContainSingle("só as finalizadas: a de hoje ainda está aberta")
            .Which.Should().Match<EvolucaoAnterior>(e => e.AtendimentoId == primeira && e.Minha && e.Texto == "Primeira consulta: dor lombar, orientado." && e.Profissional == "Dra. Ana Exemplo");

        var copia = await Evolucoes(a).CopiarUltimaAsync(aberto);
        copia.Sucesso.Should().BeTrue(copia.Mensagem);
        (copia.Valor!.DoMesmoProfissional, copia.Valor.Evolucao.Texto).Should().Be((true, "Primeira consulta: dor lombar, orientado."));

        var impressa = await Evolucoes(a).ImprimirAsync(c.Paciente, null, Hoje, Hoje);
        impressa.Sucesso.Should().BeTrue(impressa.Mensagem);
        (impressa.Valor!.Itens.Count, impressa.Valor.Recorte).Should().Be((1, "de 12/11/2026 a 12/11/2026"));
        (await Evolucoes(a).ImprimirAsync(c.Paciente, null, Hoje.AddDays(1), null)).Campo.Should().Be("de", "nenhuma evolução no recorte");
        (await Evolucoes(a).ImprimirAsync(c.Paciente, null, Hoje, Hoje.AddDays(-1))).Campo.Should().Be("ate");

        var leituras = await a.Banco().Set<LeituraDoProntuario>().Where(l => l.PacienteId == c.Paciente).Select(l => l.Onde).ToListAsync();
        leituras.Should().Contain([OndeFoiLido.Evolucoes, OndeFoiLido.EvolucaoCopiada, OndeFoiLido.ImpressaoDeEvolucoes]);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "consultorio.evolucao-copiada" && r.EntidadeId == aberto)).Should().Be(1);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "consultorio.evolucoes-impressas")).Should().Be(1);

        (await Atos(a).FinalizarAsync(aberto, Evolucao("Segunda."))).Sucesso.Should().BeTrue();
        (await Evolucoes(a).CopiarUltimaAsync(aberto)).Mensagem.Should().Contain("já foi finalizado", "a correção depois de finalizar é adendo");
    }

    [FatoComBanco]
    public async Task A_recepcao_le_e_imprime_so_com_a_permissao_nova_e_nao_copia_nada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await AtendidoAsync(c, 11, "Evolução que a recepção vai imprimir.");

        Recepcao(c);
        (await Evolucoes(a).DoPacienteAsync(c.Paciente)).Sucesso.Should().BeFalse("sem a permissão, a recepção só vê que houve atendimento");

        var recepcionista = Guid.NewGuid();
        a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, PermissoesDoConsultorio.VerEImprimirEvolucoes], recepcionista);
        var lista = await Evolucoes(a).DoPacienteAsync(c.Paciente);
        lista.Sucesso.Should().BeTrue(lista.Mensagem);
        lista.Valor!.Itens.Single().Minha.Should().BeFalse();
        var impressa = await Evolucoes(a).ImprimirAsync(c.Paciente, [lista.Valor.Itens[0].AtendimentoId], null, null);
        impressa.Sucesso.Should().BeTrue(impressa.Mensagem);
        impressa.Valor!.Recorte.Should().Be("uma evolução");
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.UsuarioId == recepcionista && (l.Onde == OndeFoiLido.Evolucoes || l.Onde == OndeFoiLido.ImpressaoDeEvolucoes)))
            .Should().Be(2, "abrir e imprimir ficam em Quem leu o prontuário, com quem");
        (await Evolucoes(a).CopiarUltimaAsync(Guid.NewGuid())).Sucesso.Should().BeFalse("a recepção não escreve nada clínico");
        (await Evolucoes(a).ModelosAsync()).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Sem_evolucao_propria_copia_a_de_outro_profissional_e_avisa_de_quem()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await AtendidoAsync(c, 11, "Evolução da Dra. Ana.");
        Recepcao(c);
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.OutroProfissional, Hoje, new TimeOnly(15, 0), TipoDeAgendamento.Consulta, null));
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(marcado.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        OutroDr(c);
        var dele = (await Atos(a).IniciarAsync(marcado.Valor.AgendamentoId)).Valor;
        var copia = await Evolucoes(a).CopiarUltimaAsync(dele);
        copia.Sucesso.Should().BeTrue(copia.Mensagem);
        copia.Valor!.DoMesmoProfissional.Should().BeFalse();
        copia.Valor.Aviso.Should().Contain("Dra. Ana Exemplo");
        copia.Valor.Evolucao.Texto.Should().Be("Evolução da Dra. Ana.");
    }

    [FatoComBanco]
    public async Task Os_modelos_da_evolucao_do_medico_e_os_compartilhados_com_a_clinica()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var docs = a.Servico<IServicoDosDocumentos>();
        Dra(c);
        var meu = await docs.SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.ModeloDaEvolucao, "Retorno de lombalgia", "Dor hoje: ___\nConduta: ___", Compartilhado: true));
        meu.Sucesso.Should().BeTrue(meu.Mensagem);
        (await docs.SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.ModeloDaEvolucao, "Só meu", "Texto: ___"))).Sucesso.Should().BeTrue();
        (await docs.SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Laudo, "Laudo", "Texto", Compartilhado: true))).Campo.Should().Be("compartilhado",
            "só o modelo da evolução se compartilha");
        (await Evolucoes(a).ModelosAsync()).Select(m => (m.Nome, m.Meu)).Should().Equal(("Retorno de lombalgia", true), ("Só meu", true));

        OutroDr(c);
        (await Evolucoes(a).ModelosAsync()).Select(m => (m.Nome, m.Meu, m.Autor)).Should().Equal([("Retorno de lombalgia", false, "Dra. Ana Exemplo")],
            "o compartilhado aparece para os colegas; o que é só dela, não");
        (await docs.SalvarTextoAsync(meu.Valor, new ModeloDeTextoInformado(TipoDeModeloDeTexto.ModeloDaEvolucao, "Outro nome", "x"))).Sucesso.Should().BeFalse("só quem criou edita");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "consultorio.modelo-da-evolucao")).Should().Be(2);
    }
}
