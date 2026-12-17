using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v120, num PostgreSQL de verdade com dados fictícios: a regra do convênio sem guia por tipo de atendimento (particular × assistência),
/// o procedimento sem regra que não segura o exame, o que entra num fechamento seguinte e a sessão de pacote na tabela do convênio.
/// Hoje é quinta, 12/11/2026.
/// </summary>
public class RepasseDoConvenioSemGuiaNoBancoTests
{
    private const string Curativo = "90000025";
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Desde = new(2026, 1, 1);

    [FatoComBanco]
    public async Task Particular_e_assistencia_tem_cada_um_a_sua_regra_e_o_que_ficou_sem_regra_entra_depois_sem_repetir()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var gaveta = await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var quemRecebe = await a.ContraparteAsync("Dra. Exemplo Imagem", TipoDeContraparte.Profissional);
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dra. Exemplo Imagem", "CRM", "654311", "SP", "225125", "Clínica geral", quemRecebe))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDoFaturamento.Configurar, PermissoesDasEspecialidades.Configurar,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao]);

        var categoria = await a.CategoriaAsync("1.01");
        var convenios = a.Servico<IServicoDeConvenios>();
        var assistencia = (await convenios.CriarComCadastroAsync("Assistência Fictícia", null, new DadosDoConvenioDeFaturamento(Guid.Empty, "", categoria, EhOperadoraAns: false))).Valor;
        var operadora = (await convenios.CriarComCadastroAsync("Operadora Fictícia", null, new DadosDoConvenioDeFaturamento(Guid.Empty, "654388", categoria))).Valor;
        var criado = await a.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Ultrassom fictício", TipoDeAgendamento.Exame, 30, null, null, null));
        criado.Sucesso.Should().BeTrue(criado.Mensagem);
        var ultrassom = criado.Valor;
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        foreach (var preco in new[]
                 {
                     new NovoPrecoDoParticular(TipoDeAgendamento.Exame, null, null, "Ultrassom", 200m, Desde, TipoDeAtendimentoId: ultrassom),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Exame, null, null, "Ultrassom (assistência)", 150m, Desde, null, ultrassom, assistencia),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Retorno, null, null, "Retorno", 100m, Desde),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, Curativo, null, "Curativo simples", 50m, Desde),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, Curativo, null, "Curativo simples (assistência)", 50m, Desde, ConvenioId: assistencia),
                 })
        {
            (await tabela.IncluirPrecoAsync(preco)).Sucesso.Should().BeTrue(preco.Descricao);
        }

        (await tabela.DefinirContasAsync(banco, banco, categoria)).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Imagem", null, new DateOnly(1982, 4, 9),
            RecepcaoNoBancoTests.Cpf("518237465"), SexoDoPaciente.Feminino, "(11) 90000-0005", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

        // 1. As regras: por tipo no particular e na assistência; no convênio que gera guia, o tipo é recusado.
        var repasses = a.Servico<IServicoDeRepasses>();
        (await repasses.OpcoesParaRegraAsync()).ConveniosDoBalcao.Should().Equal(assistencia);
        var tipoDoExame = EscolhaDoProcedimento.DoTipo(ultrassom);
        var retorno = EscolhaDoProcedimento.DaNatureza(TipoDeAgendamento.Retorno);
        NovaRegraDeRepasse Regra(Guid? convenio, string? procedimento, decimal valor, OrigemDaRegra origem = OrigemDaRegra.Todas, TipoDeRepasse tipo = TipoDeRepasse.ValorFixo,
            TipoDeAgendamento? atendimento = null) => new(prof, convenio, procedimento, tipo, valor, BaseDoRepasse.Recebido, Desde, origem, atendimento);
        foreach (var r in new[] { Regra(null, tipoDoExame, 90m), Regra(assistencia, tipoDoExame, 70m), Regra(null, retorno, 40m), Regra(assistencia, retorno, 25m, OrigemDaRegra.Convenio) })
        {
            var incluida = await repasses.IncluirRegraAsync(r);
            incluida.Sucesso.Should().BeTrue(incluida.Mensagem);
        }

        foreach (var r in new[] { Regra(operadora, tipoDoExame, 10m), Regra(operadora, retorno, 10m), Regra(operadora, null, 10m, atendimento: TipoDeAgendamento.Exame) })
        {
            var recusada = await repasses.IncluirRegraAsync(r);
            (recusada.Sucesso, recusada.Campo).Should().Be((false, "procedimento"), "o convênio que gera guia não tem tipo de atendimento");
        }

        (await repasses.ListarRegrasAsync()).Should().Contain(r => r.Alcance == "Ultrassom fictício · Assistência Fictícia" && r.Regra.EndsWith("70,00 por atendimento pela regra do convênio"))
            .And.Contain(r => r.Alcance == "Retorno · Assistência Fictícia");

        // 2. O dia: um ultrassom particular, um pela assistência com curativo, e dois retornos de pacote (um na tabela da assistência).
        var agenda = a.Servico<IServicoDaAgenda>();
        async Task<Guid> ChegouAsync(int hora, TipoDeAgendamento natureza, Guid? convenio, Guid? tipoId)
        {
            var m = await agenda.MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(hora, 0), natureza, convenio, TipoDeAtendimentoId: tipoId));
            m.Sucesso.Should().BeTrue(m.Mensagem);
            var chegada = await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(m.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0005", null, null));
            chegada.Sucesso.Should().BeTrue(chegada.Mensagem);
            return m.Valor.AgendamentoId;
        }

        var particular = await ChegouAsync(13, TipoDeAgendamento.Exame, null, ultrassom);
        var pelaAssistencia = await ChegouAsync(14, TipoDeAgendamento.Exame, assistencia, ultrassom);
        var sessaoParticular = await ChegouAsync(15, TipoDeAgendamento.Retorno, null, null);
        var sessaoNaTabela = await ChegouAsync(16, TipoDeAgendamento.Retorno, assistencia, null);
        var acrescimos = a.Servico<IServicoDosProcedimentosNoBalcao>();
        var curativo = (await acrescimos.PrepararAsync(pelaAssistencia))!.Opcoes.Single(o => o.Codigo == Curativo).Id;
        var acrescimo = await acrescimos.AcrescentarAsync(new AcrescimoInformado(pelaAssistencia, curativo, 1));
        acrescimo.Sucesso.Should().BeTrue(acrescimo.Mensagem);
        foreach (var id in new[] { particular, pelaAssistencia, sessaoParticular, sessaoNaTabela })
        {
            var atendido = await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(id);
            atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        }

        var balcao = a.Servico<IServicoDoBalcao>();
        (await balcao.AbrirCaixaAsync(gaveta, 100m)).Sucesso.Should().BeTrue();
        async Task ReceberAsync(Guid id, decimal valor)
        {
            a.Relogio.Hora = a.Relogio.Hora.AddMinutes(1);
            var recebido = await balcao.ReceberAsync(new PagamentoNoBalcao(id, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, valor)], false, Guid.NewGuid()));
            recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        }

        await ReceberAsync(particular, 200m);
        await ReceberAsync(pelaAssistencia, 150m);
        await ReceberAsync(pelaAssistencia, 50m); // o extra do curativo tem recibo próprio
        a.Relogio.Hora = a.Relogio.Hora.AddMinutes(1);
        (await acrescimos.AcrescentarAsync(new AcrescimoInformado(pelaAssistencia, curativo, 1))).Sucesso.Should().BeTrue("um segundo curativo, depois do extra pago");
        await ReceberAsync(pelaAssistencia, 50m);

        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Retornos · 2 sessões", TipoDeAgendamento.Retorno, null, 2, 200m, 90))).Valor;
        var pacote = (await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo))).Valor;
        var lido = (await pacotes.DoPacienteAsync(paciente)).Single(p => p.Id == pacote);
        var dados = a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>();
        var parcela = (await dados.PrimeiroAsync(dados.Ler<Titulo>().Where(t => t.Id == lido.TituloId)))!.Parcelas[0].Id;
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, Hoje, 200m))).Sucesso.Should().BeTrue();
        foreach (var id in new[] { sessaoParticular, sessaoNaTabela })
        {
            var consumo = await a.Servico<IConsumoDePacote>().ConsumirPorAtendimentoAsync(id);
            consumo.Sucesso.Should().BeTrue(consumo.Mensagem);
        }

        // 3. A prévia: o curativo sem regra fica de fora sozinho; o ultrassom dele entra pela regra da assistência.
        var previa = (await repasses.CalcularPreviaAsync(prof, 2026, 11))!;
        previa.Producao.Select(l => (l.Origem, l.Valor)).Should().BeEquivalentTo(new[]
        {
            (OrigemDaProducao.Particular, 90m), (OrigemDaProducao.Particular, 70m),
            (OrigemDaProducao.SessaoDePacote, 40m), (OrigemDaProducao.SessaoDePacote, 25m),
        }, o => o.WithoutStrictOrdering());
        var semRegra = previa.ParticularDeFora.Should().ContainSingle(f => f.MotivoDoParticular == MotivoDoParticularDeFora.SemRegra).Subject;
        semRegra.Frase.Should().Contain("Curativo simples");
        semRegra.Valor.Should().Be(100m, "os dois curativos, cada um uma vez, pelos recibos do extra");
        previa.Producao.Single(l => l.Valor == 70m).ValorBase.Should().Be(150m, "o extra não tira base do exame");

        // 4. Fecha, a gerente cadastra o curativo na assistência: no mês seguinte entra só ele, sem repetir o ultrassom.
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        var fechado = await repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(prof, 2026, 11, new DateOnly(2026, 12, 5)));
        fechado.Sucesso.Should().BeTrue(fechado.Mensagem);
        var doCurativo = await repasses.IncluirRegraAsync(Regra(assistencia, Curativo, 5m));
        doCurativo.Sucesso.Should().BeTrue(doCurativo.Mensagem);
        var dezembro = (await repasses.CalcularPreviaAsync(prof, 2026, 12))!;
        dezembro.Producao.Select(l => (l.ValorBase, l.Valor)).Should().Equal([(50m, 5m), (50m, 5m)], "o valor fixo de cada curativo, uma vez, sem repetir o exame");
        dezembro.ParticularDeFora.Should().BeEmpty();
    }
}
