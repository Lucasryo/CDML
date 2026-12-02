using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Implantacao.Amplimed;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Implantacao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Implantacao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace CDML.Testes.Implantacao.Amplimed;

/// <summary>
/// A importação da Amplimed pelo comando de verdade (dono, 23/11/2026), sobre o mini-dump FICTÍCIO: o ensaio não grava nada, o
/// --confirmar grava cada mapeamento pelas regras do CDML, rodar duas vezes não duplica, a base com pacientes de fora recusa sem
/// --forcar, e o relatório não leva nome nem documento. Nenhum dado real.
/// </summary>
public class ImportacaoDaAmplimedTests
{
    private static readonly string[] Pessoais =
    [
        "Ana Fictícia", "Bruno Exemplo", "Bruno Registro", "Carla Repetida", "Carla R.", "Davi Menor", "Eva Email", "Mãe Fictícia", "Alfa Fictícia",
        "Beta Fictício", "Gama Fictício", "900.100.200", "90010020055", "900.100.300", "123.456.789", "ana.ficticia@", "99999-0001", "21999990001", "900100100",
    ];

    [Fact]
    public async Task Sem_modo_ou_sem_pasta_recusa_antes_de_tocar_no_banco()
    {
        var erro = new StringWriter();
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Clinica"] = "Host=localhost;Database=nao_usado" }).Build();
        (await ComandosDaImportacao.ImportarAsync(configuracao, ["--tabelas", DumpFicticio.Pasta, "--relatorio", "x.md"], TextWriter.Null, erro)).Should().Be(2);
        (await ComandosDaImportacao.ImportarAsync(configuracao, ["--ensaio", "--confirmar", "AMPLIMED", "--tabelas", DumpFicticio.Pasta, "--relatorio", "x.md"], TextWriter.Null, erro))
            .Should().Be(2);
        (await ComandosDaImportacao.ImportarAsync(configuracao, ["--confirmar", "sim", "--tabelas", DumpFicticio.Pasta, "--relatorio", "x.md"], TextWriter.Null, erro)).Should().Be(2);
        (await ComandosDaImportacao.ImportarAsync(configuracao, ["--ensaio", "--tabelas", "/nao/existe", "--relatorio", "x.md"], TextWriter.Null, erro)).Should().Be(2);
        (await ComandosDaImportacao.ImportarAsync(configuracao, ["--ensaio", "--tabelas", DumpFicticio.Pasta], TextWriter.Null, erro)).Should().Be(2);
        erro.ToString().Should().Contain("--confirmar AMPLIMED");
    }

    [FatoComBanco]
    public async Task Ensaio_faz_tudo_e_desfaz_e_o_relatorio_nao_leva_dado_pessoal()
    {
        await using var a = await AmbienteComBanco.CriarAsync(DateOnly.FromDateTime(DateTime.Today));
        using var t = new Temporarios();
        var (codigo, saida) = await RodarAsync(a, t, "--ensaio");
        codigo.Should().Be(0, saida);
        saida.Should().Contain("Ensaio pronto (nada gravado)");

        var banco = a.Banco();
        (await banco.Set<OrigemImportada>().CountAsync()).Should().Be(0);
        (await banco.Set<Contraparte>().CountAsync(c => c.Tipo == TipoDeContraparte.Paciente)).Should().Be(0);
        (await banco.Set<Agendamento>().CountAsync()).Should().Be(0);
        (await banco.Set<AtendimentoClinico>().CountAsync()).Should().Be(0);
        (await banco.Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == ImportadorDaAmplimed.AcaoDaTrilha)).Should().Be(0, "a trilha do ensaio também é desfeita");
        Directory.EnumerateFiles(t.Arquivos, "*", SearchOption.AllDirectories).Should().BeEmpty("o ensaio não guarda arquivo nenhum");

        var relatorio = await File.ReadAllTextAsync(t.Relatorio);
        relatorio.Should().Contain("ENSAIO").And.Contain("| Pacientes |").And.Contain("pacientes** · sem nome");
        foreach (var p in Pessoais)
        {
            relatorio.Should().NotContain(p, "o relatório só leva o id de lá e o motivo");
        }

        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(t.Relatorio).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [FatoComBanco]
    public async Task Confirmar_grava_cada_mapeamento_pelas_regras_e_rodar_de_novo_nao_duplica()
    {
        await using var a = await AmbienteComBanco.CriarAsync(DateOnly.FromDateTime(DateTime.Today));
        await a.PlanoInicialAsync();
        using var t = new Temporarios();
        var (codigo, saida) = await RodarAsync(a, t, "--confirmar", "AMPLIMED");
        codigo.Should().Be(0, saida);
        var relatorio = await File.ReadAllTextAsync(t.Relatorio);
        var banco = a.Banco();
        var o = await banco.Set<OrigemImportada>().AsNoTracking().ToDictionaryAsync(x => x.Tabela + "/" + x.IdDeOrigem, x => x.IdNoCdml);

        // 1. Profissionais: o Médico completo entra ativo; o sem conselho entra desativado com "A INFORMAR"; o inativo lá fica desativado; o Atendente fica fora.
        var alfa = await banco.Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == o["usuarios/1000001"]);
        (alfa.Conselho, alfa.NumeroNoConselho, alfa.UfDoConselho, alfa.Cbo, alfa.Ativo).Should().Be(("CRM", "900101", "RJ", "225125", true));
        var beta = await banco.Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == o["usuarios/1000002"]);
        (beta.Conselho, beta.Ativo, beta.Incompleto).Should().Be((ProfissionalDaClinica.AInformar, false, true));
        beta.NumeroNoConselho.Should().StartWith("A INF ");
        (await banco.Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == o["usuarios/1000004"])).Ativo.Should().BeFalse("estava inativo lá");
        (await banco.Set<OrigemImportada>().AnyAsync(o => o.Tabela == "usuarios" && o.IdDeOrigem == "1000003")).Should().BeFalse("o Atendente não vira profissional");
        (await banco.Set<CDML.Dominio.Acesso.Usuario>().CountAsync()).Should().Be(0, "nenhuma conta de acesso é criada");
        relatorio.Should().Contain("usuarios.codu 1000002");

        // 2. Tipos e convênios: "Particular" não é convênio.
        (await banco.Set<TipoDeAtendimentoDaAgenda>().AsNoTracking().SingleAsync(x => x.Id == o["procedimentos/3"])).Ativo.Should().BeFalse();
        (await banco.Set<TipoDeAtendimentoDaAgenda>().AsNoTracking().SingleAsync(x => x.Id == o["procedimentos/2"])).Natureza.Should().Be(TipoDeAgendamento.Retorno);
        (await banco.Set<ConvenioDeFaturamento>().CountAsync()).Should().Be(2);
        (await banco.Set<OrigemImportada>().AnyAsync(o => o.Tabela == "convenios" && o.IdDeOrigem == "1")).Should().BeFalse();

        // 3. Pacientes: CPF válido, inválido (sem CPF), repetido (juntado), menor com a mãe de responsável, e-mail recusado (entra sem), sem nome (recusado).
        var ana = await banco.Set<Contraparte>().AsNoTracking().SingleAsync(c => c.Id == o["pacientes/1"]);
        ana.Documento.Should().Be("90010020055");
        ana.Telefone.Should().Be("(21) 99999-0001");
        ana.Endereco.Should().Be("Rua Fictícia, 10, casa 2 · Centro Fictício · Cidade Fictícia/RJ · CEP 28000-000");
        ana.Consentimento.WhatsApp.Should().BeFalse("o consentimento não vem da Amplimed: nada de WhatsApp automático");
        var fichaAna = await banco.Set<Paciente>().AsNoTracking().SingleAsync(p => p.Id == ana.Id);
        (fichaAna.Sexo, fichaAna.DataDeNascimento).Should().Be((SexoDoPaciente.Feminino, new DateOnly(1980, 5, 10)));
        fichaAna.ObservacaoAdministrativa.Should().Contain("RG: 900100100");
        (await banco.Set<CarteirinhaDoPaciente>().AsNoTracking().SingleAsync(c => c.PacienteId == ana.Id)).Numero.Should().Be("FIC-123");
        (await banco.Set<Contraparte>().AsNoTracking().SingleAsync(c => c.Id == o["pacientes/2"])).Documento.Should().BeNull();
        (await banco.Set<Paciente>().AsNoTracking().SingleAsync(p => p.Id == o["pacientes/2"])).ObservacaoAdministrativa.Should().Contain("Nome de registro na Amplimed");
        o["pacientes/4"].Should().Be(o["pacientes/3"], "CPF repetido lá: a mesma pessoa");
        var davi = await banco.Set<Paciente>().AsNoTracking().SingleAsync(p => p.Id == o["pacientes/5"]);
        (davi.ResponsavelNome, davi.ResponsavelParentesco).Should().Be(("Mãe Fictícia Teste", "Mãe"));
        (await banco.Set<Contraparte>().AsNoTracking().SingleAsync(c => c.Id == o["pacientes/6"])).Email.Should().BeNull();
        (await banco.Set<OrigemImportada>().AnyAsync(o => o.Tabela == "pacientes" && o.IdDeOrigem == "7")).Should().BeFalse();
        (await banco.Set<Contraparte>().CountAsync(c => c.Tipo == TipoDeContraparte.Paciente)).Should().Be(5);
        relatorio.Should().Contain("CPF inválido lá").And.Contain("CPF repetido lá").And.Contain("pacientes** · sem nome · 1 · ids: 7");

        // Alergias: o texto e a lista de lá, sem repetir; a apagada lá fica fora.
        (await banco.Set<ProblemaDoPaciente>().Where(p => p.PacienteId == ana.Id).Select(p => p.Descricao).ToListAsync())
            .Should().BeEquivalentTo("Dipirona", "Penicilina (Manchas na pele)");
        (await banco.Set<ProblemaDoPaciente>().CountAsync(p => p.PacienteId == o["pacientes/2"])).Should().Be(0);

        // 4. Agenda: o passado é histórico (sem conta), o futuro entra pela marcação normal (v91: no horário da clínica, horário normal).
        async Task<Agendamento> Ag(string id) => await banco.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == o["eventos/" + id]);
        (await Ag("101")).Situacao.Should().Be(SituacaoDoAgendamento.Atendido);
        (await Ag("101")).Guia.Should().Be(GuiaDoAtendimento.NaoSeAplica, "o histórico de convênio não vira guia pendente");
        (await Ag("102")).Situacao.Should().Be(SituacaoDoAgendamento.Faltou);
        (await Ag("103")).MotivoDoCancelamento.Should().Be("Cancelado na Amplimed: Paciente desmarcou");
        (await Ag("104")).MotivoDoCancelamento.Should().Be("Reagendado na Amplimed");
        (await Ag("105")).Situacao.Should().Be(SituacaoDoAgendamento.Faltou);
        (await Ag("106")).Situacao.Should().Be(SituacaoDoAgendamento.Atendido, "Esperando com consulta no dia");
        var futuro = await Ag("107");
        (futuro.Situacao, futuro.Data, futuro.Encaixe).Should().Be((SituacaoDoAgendamento.Agendado, new DateOnly(2030, 1, 14), false));
        (await Ag("108")).Situacao.Should().Be(SituacaoDoAgendamento.Confirmado);
        (await banco.Set<OrigemImportada>().AnyAsync(o => o.Tabela == "eventos" && (o.IdDeOrigem == "109" || o.IdDeOrigem == "110" || o.IdDeOrigem == "111"))).Should().BeFalse();
        var passados = await banco.Set<Agendamento>().Where(x => x.Data < new DateOnly(2030, 1, 1)).Select(x => x.Id).ToListAsync();
        var chaves = passados.Select(id => "atendimento:" + id.ToString("N")).ToList();
        (await banco.Set<Titulo>().CountAsync(x => x.ChaveDeOrigem != null && chaves.Contains(x.ChaveDeOrigem))).Should().Be(0, "o passado não vira conta a receber");
        (await banco.Set<MensagemDeWhatsApp>().CountAsync()).Should().Be(0, "nada de WhatsApp na importação");

        // 5. Consultas: finalizadas, só leitura, com o selo, ligadas ao horário do dia; texto limpo; sinais medidos; CIDs.
        var at = await banco.Set<AtendimentoClinico>().AsNoTracking().SingleAsync(x => x.Id == o["consulta/501"]);
        (at.Finalizado, at.ImportadoDe, at.AgendamentoId, at.Cid).Should().Be((true, "Amplimed", o["eventos/101"], "J06.9"));
        (at.PressaoSistolica, at.PressaoDiastolica, at.Peso, at.Altura, at.Temperatura).Should().Be((120, 80, 70.5m, 170, (decimal?)null));
        at.Evolucao.Should().Contain("Queixa e história\nPaciente relata dor; piora à noite.").And.Contain("• item um").And.Contain("Exame físico\nBom estado geral")
            .And.Contain("Sinais vitais: PA 120/80 mmHg").And.Contain("CID-10: J06.9 – Infecção aguda").And.Contain("R51 – Cefaleia")
            .And.NotContain("<").And.NotContain("alert");
        var longo = await banco.Set<AtendimentoClinico>().AsNoTracking().SingleAsync(x => x.Id == o["consulta/502"]);
        longo.Evolucao!.Length.Should().BeLessThanOrEqualTo(AtendimentoClinico.EvolucaoMaxima);
        (await banco.Set<AdendoDaEvolucao>().CountAsync(d => d.AtendimentoId == longo.Id)).Should().BeGreaterThan(0, "a continuação do texto longo não se perde");
        var semHorario = await banco.Set<AtendimentoClinico>().AsNoTracking().SingleAsync(x => x.Id == o["consulta/503"]);
        (await banco.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == semHorario.AgendamentoId)).Situacao.Should().Be(SituacaoDoAgendamento.Atendido);
        semHorario.Temperatura.Should().Be(36.8m);

        // 6 e 7. Documentos e pedidos de exame: históricos, texto limpo, nada na central de documentos.
        var receita = await banco.Set<DocumentoImportado>().AsNoTracking().SingleAsync(x => x.Id == o["documentosprescricoes/1"]);
        (receita.Tipo, receita.AtendimentoId).Should().Be((TipoDeDocumentoImportado.Receita, at.Id));
        receita.Texto.Should().Contain("1. Remédio Fictício 500 mg; 1 comprimido de 8/8 h");
        (await banco.Set<DocumentoImportado>().AsNoTracking().SingleAsync(x => x.Id == o["documentosprescricoes/2"])).Titulo.Should().Be("Atestado Fictício");
        (await banco.Set<OrigemImportada>().AnyAsync(o => o.Tabela == "documentosprescricoes" && o.IdDeOrigem == "3")).Should().BeFalse();
        var pedido = await banco.Set<DocumentoImportado>().AsNoTracking().SingleAsync(x => x.Id == o["pedidos_exames/1"]);
        pedido.Texto.Should().Contain("• Exame Fictício Com Resultado (TUSS 40304361) — resultado: 13,5 (20/03/2025)")
            .And.Contain("• Exame Fictício Personalizado — resultado: Normal (20/03/2025)").And.Contain("Indicação clínica\nCheck-up fictício");
        // Os exames do pedido vêm de tiss_autorizacoes_proc (pelo id_pedido): nome, TUSS e quantidade; a indicação do item quando a do pedido é vazia.
        var soItens = await banco.Set<DocumentoImportado>().AsNoTracking().SingleAsync(x => x.Id == o["pedidos_exames/3"]);
        soItens.Titulo.Should().Be("Pedido de exames (2)");
        soItens.Texto.Should().Be("Exames\n• Hemograma fictício (TUSS 40301630)\n• Glicemia fictícia (TUSS 40302040, 2x)\n\nIndicação clínica\nControle fictício anual",
            "o item apagado lá fica fora");
        o.Should().NotContainKey("pedidos_exames/4", "pedido sem item continua recusado");
        relatorio.Should().Contain("**pedidos_exames** · sem exame").And.Contain("tiss_autorizacoes_proc: 1 linha(s) com id_pedido 0 ou vazio");
        relatorio.Should().NotContain("Consulta de guia fictícia sem pedido");

        // As quebras do relatório.
        relatorio.Should().Contain("| Agendamentos passados | Atendido | 2 |").And.Contain("| Agendamentos passados | Falta | 2 |")
            .And.Contain("| Agendamentos passados | Cancelado | 2 |").And.Contain("| Agendamentos futuros | Agendado | 1 |")
            .And.Contain("| Agendamentos futuros | Confirmado | 1 |").And.NotContain("Dos quais entraram como encaixe", "v91: no horário da clínica, o futuro entra como horário normal")
            .And.Contain("| Documentos importados | Receitas | 1 |").And.Contain("| Documentos importados | Documentos | 1 |")
            .And.Contain("| Documentos importados | Pedidos de exame | 2 |").And.Contain("| Atendimentos | Adendos de continuação (evolução longa) |")
            .And.Contain("| Profissionais | Ativos | 1 |").And.Contain("| Profissionais | \"A INFORMAR\" (cadastro incompleto, desativados) | 1 |")
            .And.Contain("| Profissionais | Inativos lá (desativados aqui) | 1 |");
        (await banco.Set<OrigemImportada>().AnyAsync(o => o.Tabela == "pedidos_exames" && o.IdDeOrigem == "2")).Should().BeFalse("apagado lá");
        (await banco.Set<Prescricao>().CountAsync()).Should().Be(0, "não vira receita nova");
        (await banco.Set<DocumentoNaCentralDeDocumentos>().CountAsync()).Should().Be(0, "não conta no controle de emitidos");

        // 8. Arquivos: o PDF e a foto viram anexo; o que não veio no zip vai para o relatório.
        var anexo = await banco.Set<AnexoDoPaciente>().AsNoTracking().SingleAsync(x => x.Id == o["pacsdoc/1"]);
        (anexo.Tipo, anexo.TipoDeConteudo, anexo.DataDoDocumento).Should().Be((TipoDeAnexo.Documento, "application/pdf", new DateOnly(2025, 3, 10)));
        (await banco.Set<AnexoDoPaciente>().AsNoTracking().SingleAsync(x => x.Id == o["pacientes.fotopac/1"])).Tipo.Should().Be(TipoDeAnexo.Imagem);
        relatorio.Should().Contain("o arquivo não veio no zip");

        // 9. Financeiro e o que ficou de fora: só no relatório.
        relatorio.Should().Contain("faturamentoentrada: 2 linha(s)").And.Contain("eventos_excluidos (1)").And.Contain("pacsimg: 1 imagem(ns) apagada(s)");

        // Imagens do prontuário (pacsimg): a achada (sem a query do endereço), a BMP como veio, a DICOM genérica; a que falta e a apagada ficam fora.
        var img = await banco.Set<AnexoDoPaciente>().AsNoTracking().SingleAsync(x => x.Id == o["pacsimg/1"]);
        (img.Tipo, img.TipoDeConteudo, img.Descricao, img.NomeOriginal, img.AtendimentoId, img.DataDoDocumento)
            .Should().Be((TipoDeAnexo.Imagem, "image/jpeg", "Lesão fictícia no braço", "img-1.jpeg", (Guid?)null, new DateOnly(2025, 3, 10)));
        img.EnviadoPorNome.Should().Be("Dra. Alfa Fictícia (Amplimed)");
        var bmp = await banco.Set<AnexoDoPaciente>().AsNoTracking().SingleAsync(x => x.Id == o["pacsimg/3"]);
        (bmp.Tipo, bmp.TipoDeConteudo, bmp.Descricao).Should().Be((TipoDeAnexo.Imagem, "image/bmp", "Imagem do prontuário (Amplimed)"));
        (await banco.Set<AnexoDoPaciente>().AsNoTracking().SingleAsync(x => x.Id == o["pacsimg/4"])).Should()
            .Match<AnexoDoPaciente>(x => x.Tipo == TipoDeAnexo.Outro && x.TipoDeConteudo == "application/dicom");
        o.Should().NotContainKey("pacsimg/2").And.NotContainKey("pacsimg/5");
        relatorio.Should().Contain("**pacsimg** · o arquivo não veio no zip · 1 · ids: 2").And.Contain("DICOM: entrou como anexo genérico");
        Directory.EnumerateFiles(t.Arquivos, "*", SearchOption.AllDirectories).Count(f => !Path.GetFileName(f).StartsWith('.')).Should().Be(5,
            "o PDF, a foto do cadastro e as três imagens; a miniatura de lá não é guardada");
        (await banco.Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == ImportadorDaAmplimed.AcaoDaTrilha)).Should().Be(2, "trilha no início e no fim");
        foreach (var p in Pessoais)
        {
            relatorio.Should().NotContain(p);
        }

        // A linha do tempo e a folha: o selo aparece e o documento abre inteiro (para quem lê o prontuário).
        a.Usuario.Entrar("Direção Clínica Fictícia", [PermissoesDoConsultorio.VerProntuario, PermissoesDoConsultorio.VerTodos]);
        var historico = await a.Servico<IConsultasDoConsultorio>().HistoricoAsync(ana.Id);
        historico!.Itens.Should().Contain(i => i.Tipo == TipoNoHistorico.Atendimento && i.Titulo.EndsWith("· Importado da Amplimed"));
        historico.Itens.Should().Contain(i => i.Tipo == TipoNoHistorico.DocumentoImportado && i.Titulo == "Receita · Importado da Amplimed");
        var lido = await a.Servico<IConsultasDoConsultorio>().DocumentoImportadoAsync(receita.Id);
        (lido!.Selo, lido.Texto).Should().Be(("Importado da Amplimed", receita.Texto));

        // v102 (dono, 02/12/2026: "o médico precisa ver o histórico... a evolução, o que foi escrito"): o histórico de evoluções traz
        // a consulta importada com o selo e o TEXTO INTEIRO (o mesmo gravado, já limpo do HTML), e a leitura vai para Quem leu.
        var evolucoes = await a.Servico<IServicoDasEvolucoes>().DoPacienteAsync(ana.Id);
        evolucoes.Sucesso.Should().BeTrue(evolucoes.Mensagem);
        evolucoes.Valor!.Itens.Should().Contain(e => e.AtendimentoId == at.Id && e.Selo == "Importado da Amplimed" && e.Texto == at.Evolucao);
        (await banco.Set<LeituraDoProntuario>().CountAsync(l => l.PacienteId == ana.Id && l.Onde == OndeFoiLido.Evolucoes)).Should().BeGreaterThan(0);

        // Fora do atendimento, o médico (só "atender") acha a paciente na lista de Pacientes (Consultório › Pacientes); sem
        // "atender" e sem a recepção, a lista continua fechada.
        a.Usuario.Entrar("Dra. Alfa Fictícia", [PermissoesDoConsultorio.Atender, PermissoesDoConsultorio.VerProntuario]);
        (await a.Servico<IServicoDePacientes>().ListarAsync(new PedidoDaListaDePacientes("90010020055"))).Pagina.Itens.Should().ContainSingle(x => x.PacienteId == ana.Id);
        (await a.Servico<IServicoDePacientes>().ConveniosAsync()).Should().NotBeNull("o filtro de convênio da lista");
        a.Usuario.Entrar("Sem Acesso Fictício", [PermissoesDoConsultorio.Anexar]);
        await FluentActions.Awaiting(() => a.Servico<IServicoDePacientes>().ListarAsync(new PedidoDaListaDePacientes("90010020055"))).Should().ThrowAsync<UnauthorizedAccessException>();

        // Rodar de novo não duplica nada.
        var contagens = await ContarAsync(a);
        var (codigo2, saida2) = await RodarAsync(a, t, "--confirmar", "AMPLIMED", "--forcar");
        codigo2.Should().Be(0, saida2);
        (await ContarAsync(a)).Should().Be(contagens);
        (await File.ReadAllTextAsync(t.Relatorio)).Should().Contain("| Pacientes | 7 | 0 | 6 | 1 |", "na segunda rodada todos já estavam (o sem nome continua recusado)");
    }

    [FatoComBanco]
    public async Task Base_com_pacientes_de_fora_recusa_sem_forcar()
    {
        await using var a = await AmbienteComBanco.CriarAsync(DateOnly.FromDateTime(DateTime.Today));
        await a.ContraparteAsync("Paciente Já Cadastrado Fictício");
        using var t = new Temporarios();
        var (codigo, saida) = await RodarAsync(a, t, "--confirmar", "AMPLIMED");
        codigo.Should().Be(3);
        saida.Should().Contain("--forcar");
        (await a.Banco().Set<OrigemImportada>().CountAsync()).Should().Be(0);
        (await RodarAsync(a, t, "--ensaio", "--forcar")).Codigo.Should().Be(0);
    }

    private static async Task<(int, int, int, int, int, int)> ContarAsync(AmbienteComBanco a)
    {
        var b = a.Banco();
        return (await b.Set<OrigemImportada>().CountAsync(), await b.Set<Contraparte>().CountAsync(), await b.Set<Agendamento>().CountAsync(),
            await b.Set<AtendimentoClinico>().CountAsync(), await b.Set<DocumentoImportado>().CountAsync(), await b.Set<AnexoDoPaciente>().CountAsync());
    }

    private static async Task<(int Codigo, string Saida)> RodarAsync(AmbienteComBanco a, Temporarios t, params string[] modo)
    {
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Clinica"] = a.Banco().Database.GetConnectionString(),
            ["Arquivos:Pasta"] = t.Arquivos,
            ["Financeiro:TarefasLigadas"] = "false",
            ["Cobranca:TarefaLigada"] = "false",
        }).Build();
        var saida = new StringWriter();
        string[] args = [.. modo, "--tabelas", DumpFicticio.Pasta, "--midia", t.Midia, "--relatorio", t.Relatorio];
        var codigo = await ComandosDaImportacao.ImportarAsync(configuracao, args, saida, saida);
        return (codigo, saida.ToString());
    }

    /// <summary>As pastas do teste: a mídia fictícia (um PDF e uma foto inventados), os arquivos guardados e o relatório.</summary>
    private sealed class Temporarios : IDisposable
    {
        private readonly string _raiz = Directory.CreateTempSubdirectory("cdml-amplimed-").FullName;

        public Temporarios()
        {
            Directory.CreateDirectory(Path.Combine(Midia, "amplimedfilespron"));
            Directory.CreateDirectory(Path.Combine(Midia, "amplimedfotospac"));
            Directory.CreateDirectory(Arquivos);
            File.WriteAllText(Path.Combine(Midia, "amplimedfilespron", "doc-1.pdf"), "%PDF-1.4 documento fictício");
            File.WriteAllBytes(Path.Combine(Midia, "amplimedfotospac", "foto-1.png"), [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3]);
            var pron = Directory.CreateDirectory(Path.Combine(Midia, "amplimedfotospron")).FullName;
            File.WriteAllBytes(Path.Combine(pron, "img-1.jpeg"), [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]);
            File.WriteAllBytes(Path.Combine(pron, "thumb-1.jpeg"), [0xFF, 0xD8, 0xFF, 0xE0, 9]);
            File.WriteAllBytes(Path.Combine(pron, "img-3.bmp"), [0x42, 0x4D, 4, 5, 6]);
            File.WriteAllBytes(Path.Combine(pron, "img-4.dcm"), [0, 0, 0, 0, 0x44, 0x49, 0x43, 0x4D, 7]);
        }

        public string Midia => Path.Combine(_raiz, "midia");

        public string Arquivos => Path.Combine(_raiz, "arquivos");

        public string Relatorio => Path.Combine(_raiz, "relatorio.md");

        public void Dispose() => Directory.Delete(_raiz, true);
    }
}
