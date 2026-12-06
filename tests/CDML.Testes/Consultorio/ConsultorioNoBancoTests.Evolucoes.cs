using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro;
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
        var atendido = await AtendidoAsync(c, 11, "Evolução que a recepção vai imprimir.");
        var modeloDaDra = await a.Banco().Set<ModeloDeTexto>().AsNoTracking().Select(m => (Guid?)m.Id).FirstOrDefaultAsync();
        var modelosAntes = await a.Banco().Set<ModeloDeTexto>().CountAsync();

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

        // Modelo da evolução é ato do médico: a recepção, mesmo com "Ver e imprimir evoluções", não salva nem usa (nada é gravado).
        var salvar = await Evolucoes(a).SalvarComoModeloAsync(atendido, new ModeloDaEvolucaoInformado("Modelo da recepção", "Queixa: ___", Compartilhar: true));
        salvar.Sucesso.Should().BeFalse();
        salvar.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        var usar = await Evolucoes(a).UsarModeloAsync(atendido, modeloDaDra ?? Guid.NewGuid());
        usar.Sucesso.Should().BeFalse();
        usar.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        (await a.Banco().Set<ModeloDeTexto>().CountAsync()).Should().Be(modelosAntes, "nenhum modelo novo");
        (await a.Banco().Set<RegistroDeAuditoria>().AnyAsync(r => r.Acao == "consultorio.modelo-da-evolucao")).Should().BeFalse();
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
    [FatoComBanco]
    public async Task Salvar_como_modelo_tira_o_nome_do_paciente_recusa_nome_repetido_e_atualiza_o_existente()
    {
        // Dono, 06/12/2026: "crie também a opção de criar modelo de evolução, para assim os médicos conseguirem replicar as evoluções".
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 15);
        Dra(c);
        var aberto = (await Atos(a).IniciarAsync(ag)).Valor;

        var salvo = await Evolucoes(a).SalvarComoModeloAsync(aberto, new ModeloDaEvolucaoInformado("Retorno de lombalgia",
            "Paciente Lívia Exemplo Prado refere melhora da dor.\nPA: ___ mmHg\nConduta: manter fisioterapia.", Compartilhar: true));
        salvo.Sucesso.Should().BeTrue(salvo.Mensagem);
        var idDoModelo = salvo.Valor!.Id;
        salvo.Valor.Should().Match<ModeloDaEvolucaoSalvo>(s => !s.Atualizado && s.NomesDoPacienteTirados == 1 && s.Lacunas == 2);
        var gravado = await a.Banco().Set<ModeloDeTexto>().SingleAsync(m => m.Id == idDoModelo);
        (gravado.Tipo, gravado.ProfissionalId, gravado.Compartilhado).Should().Be((TipoDeModeloDeTexto.ModeloDaEvolucao, c.Profissional, true));
        gravado.Texto.Should().Be("Paciente ___ refere melhora da dor.\nPA: ___ mmHg\nConduta: manter fisioterapia.", "o nome do paciente não vai para o modelo (LGPD)");

        var repetido = await Evolucoes(a).SalvarComoModeloAsync(aberto, new ModeloDaEvolucaoInformado("RETORNO DE LOMBALGIA", "Outro texto: ___"));
        (repetido.Sucesso, repetido.Campo, repetido.Mensagem).Should().Be((false, "nome", CDML.Aplicacao.Consultorio.Modelos.ModelosDaEvolucao.FraseNomeRepetido));
        var semNome = await Evolucoes(a).SalvarComoModeloAsync(aberto, new ModeloDaEvolucaoInformado(" ", "Texto: ___"));
        semNome.Campo.Should().Be("nome", "o nome é obrigatório no modelo da evolução");

        var atualizado = await Evolucoes(a).SalvarComoModeloAsync(aberto, new ModeloDaEvolucaoInformado("Retorno de lombalgia", "Outro texto: ___", AtualizarOExistente: true));
        atualizado.Sucesso.Should().BeTrue(atualizado.Mensagem);
        (atualizado.Valor!.Id, atualizado.Valor.Atualizado).Should().Be((idDoModelo, true));
        (await a.Banco().Set<ModeloDeTexto>().CountAsync(m => m.ProfissionalId == c.Profissional && m.Tipo == TipoDeModeloDeTexto.ModeloDaEvolucao)).Should().Be(1, "atualizar não cria outro");
        (await a.Banco().Set<ModeloDeTexto>().AsNoTracking().SingleAsync(m => m.Id == idDoModelo)).Should().Match<ModeloDeTexto>(m => m.Texto == "Outro texto: ___" && !m.Compartilhado);

        // Em Meus modelos vale a mesma regra do nome; o colega pode ter um modelo com o mesmo nome.
        (await a.Servico<IServicoDosDocumentos>().SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.ModeloDaEvolucao, "Retorno de lombalgia", "x"))).Campo
            .Should().Be("nome");
        (await Evolucoes(a).ModelosAsync()).Should().ContainSingle(m => m.Nome == "Retorno de lombalgia" && m.Meu, "o modelo salvo já aparece no Usar modelo");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "consultorio.modelo-da-evolucao" && r.EntidadeId == idDoModelo)).Should().Be(2);

        OutroDr(c);
        (await Evolucoes(a).SalvarComoModeloAsync(aberto, new ModeloDaEvolucaoInformado("Retorno de lombalgia", "Texto: ___"))).Sucesso
            .Should().BeFalse("só quem atende salva o modelo a partir do próprio atendimento");
    }

    [FatoComBanco]
    public async Task Modelos_da_evolucao_desligados_o_motor_recusa_salvar_e_usar_sem_gravar()
    {
        // A tela esconde o botão; o motor também confere (a regra não mora só na tela).
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 15);
        Dra(c);
        var aberto = (await Atos(a).IniciarAsync(ag)).Valor;
        var antes = (await Evolucoes(a).SalvarComoModeloAsync(aberto, new ModeloDaEvolucaoInformado("Retorno", "PA: ___ mmHg"))).Valor!.Id;

        await DesligarRecursoAsync(a, CDML.Dominio.Recursos.CatalogoDeRecursos.ModelosDoMedico);

        var salvo = await Evolucoes(a).SalvarComoModeloAsync(aberto, new ModeloDaEvolucaoInformado("Outro", "Conduta: ___"));
        (salvo.Sucesso, salvo.Mensagem).Should().Be((false, ServicoDasEvolucoes.FraseModelosDesligados));
        var usado = await Evolucoes(a).UsarModeloAsync(aberto, antes);
        (usado.Sucesso, usado.Mensagem).Should().Be((false, ServicoDasEvolucoes.FraseModelosDesligados));
        (await a.Banco().Set<ModeloDeTexto>().CountAsync(m => m.ProfissionalId == c.Profissional && m.Tipo == TipoDeModeloDeTexto.ModeloDaEvolucao))
            .Should().Be(1, "desligado, nada é gravado");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "consultorio.modelo-da-evolucao")).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Usar_modelo_escreve_o_que_o_sistema_sabe_marca_o_que_nao_sabe_e_respeita_de_quem_e()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 15);
        Dra(c);
        var aberto = (await Atos(a).IniciarAsync(ag)).Valor;
        // Um modelo antigo, gravado antes da regra "nenhuma chave em tela" (27/11): a chave conhecida vira o dado, ou lacuna.
        var antigo = ModeloDeTexto.Criar(c.Profissional, TipoDeModeloDeTexto.ModeloDaEvolucao, "Antigo com chaves", "{paciente}, {idade}. Conduta: ___. {cid} {meu campo}", a.Relogio.Agora);
        var doColega = ModeloDeTexto.Criar(c.OutroProfissional, TipoDeModeloDeTexto.ModeloDaEvolucao, "Só do colega", "Texto: ___", a.Relogio.Agora);
        var banco = a.Banco();
        banco.AddRange(antigo, doColega);
        await banco.SaveChangesAsync();

        var pronto = await Evolucoes(a).UsarModeloAsync(aberto, antigo.Id);
        pronto.Sucesso.Should().BeTrue(pronto.Mensagem);
        pronto.Valor!.Texto.Should().Be("Lívia Exemplo Prado, 36 anos. Conduta: ___. ___ {meu campo}", "nenhuma chave conhecida crua chega à evolução");
        pronto.Valor.Lacunas.Should().Be(2);

        (await Evolucoes(a).UsarModeloAsync(aberto, doColega.Id)).Sucesso.Should().BeFalse("o modelo do colega só vale se ele compartilhar");
        doColega.Compartilhar(true, a.Relogio.Agora);
        await banco.SaveChangesAsync();
        (await Evolucoes(a).UsarModeloAsync(aberto, doColega.Id)).Valor!.Texto.Should().Be("Texto: ___");

        (await Atos(a).FinalizarAsync(aberto, Evolucao("Evolução escrita."))).Sucesso.Should().BeTrue();
        (await Evolucoes(a).UsarModeloAsync(aberto, antigo.Id)).Mensagem.Should().Contain("já foi finalizado");
    }

    [FatoComBanco]
    public async Task Usar_modelo_poe_os_sinais_medidos_hoje_neste_atendimento_e_nunca_os_de_outro_dia()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 15);
        Dra(c);
        var aberto = (await Atos(a).IniciarAsync(ag)).Valor;
        var modelo = ModeloDeTexto.Criar(c.Profissional, TipoDeModeloDeTexto.ModeloDaEvolucao, "Retorno com sinais",
            "PA: ___ mmHg · FC: ___ bpm\nTemperatura: ___ °C\nGlicemia: ___ mg/dL\nFR: ___ irpm\nConduta: ___", a.Relogio.Agora);
        var banco = a.Banco();
        banco.Add(modelo);
        await banco.SaveChangesAsync();

        // Nada medido ainda: tudo continua lacuna.
        var semNada = (await Evolucoes(a).UsarModeloAsync(aberto, modelo.Id)).Valor!;
        (semNada.PreenchidasComSinais, semNada.Lacunas).Should().Be((0, 6));

        (await Atos(a).SalvarEvolucaoAsync(aberto, new EvolucaoInformada(null, null, new SinaisVitais(128, 82, 76, Peso: 70.5m), "Rascunho.", null))).Sucesso.Should().BeTrue();
        (await V8(a).RegistrarGlicemiaAsync(aberto, 104, false)).Sucesso.Should().BeTrue();

        var pronto = await Evolucoes(a).UsarModeloAsync(aberto, modelo.Id);
        pronto.Sucesso.Should().BeTrue(pronto.Mensagem);
        pronto.Valor!.Texto.Should().Be("PA: 128/82 mmHg · FC: 76 bpm\nTemperatura: ___ °C\nGlicemia: 104 mg/dL\nFR: ___ irpm\nConduta: ___",
            "o medido hoje entra; a temperatura não foi medida e FR o atendimento não registra: ficam lacuna");
        (pronto.Valor.PreenchidasComSinais, pronto.Valor.Lacunas).Should().Be((3, 3));

        // No dia seguinte (o atendimento ainda aberto), o sinal de ontem não é o de hoje: nenhum entra.
        a.Relogio.Hoje = a.Relogio.Hoje.AddDays(1);
        var amanha = (await Evolucoes(a).UsarModeloAsync(aberto, modelo.Id)).Valor!;
        (amanha.PreenchidasComSinais, amanha.Lacunas).Should().Be((0, 6), "valor de outro dia seria palpite");

        // Salvar o texto hoje não remede ontem: a tela reenvia os mesmos sinais e a hora do salvamento muda, a da medição não.
        (await Atos(a).SalvarEvolucaoAsync(aberto, new EvolucaoInformada(null, null, new SinaisVitais(128, 82, 76, Peso: 70.5m), "Rascunho de hoje.", null)))
            .Sucesso.Should().BeTrue();
        var depoisDeSalvar = (await Evolucoes(a).UsarModeloAsync(aberto, modelo.Id)).Valor!;
        (depoisDeSalvar.PreenchidasComSinais, depoisDeSalvar.Lacunas).Should().Be((0, 6),
            "os sinais foram medidos ontem, no dia em que o atendimento começou; salvar hoje não os torna de hoje");
    }
}
