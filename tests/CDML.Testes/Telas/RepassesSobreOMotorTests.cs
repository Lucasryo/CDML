using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Telas;

/// <summary>
/// A ligação da tela Repasses sobre o serviço DE VERDADE, num PostgreSQL de verdade: o que a tela manda chega ao
/// serviço, o campo em branco e a recusa do motor voltam com o nome do campo da tela, e fechar gera a conta a pagar.
/// </summary>
public sealed class RepassesSobreOMotorTests
{
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Repasse", "CRM", "654321", "SP", "225125");

    private static RepassesSobreOMotor Tela(AmbienteComBanco a) => new(a.Servico<IServicoDeRepasses>());

    [FatoComBanco]
    public async Task Da_regra_ao_fechamento_pela_tela_com_as_recusas_no_campo_certo()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var paciente = await a.ContraparteAsync("Paciente Teste Repasse");
        var quemRecebe = await a.ContraparteAsync("Dra. Exemplo Repasse", TipoDeContraparte.Profissional);
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(
            new DadosDoConvenioDeFaturamento(await a.ContraparteAsync("Convênio Alfa Saúde", TipoDeContraparte.Convenio), "123456", await a.CategoriaAsync("1.03")))).Valor;
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio, "10101012", "Consulta em consultório", 150m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        await a.EspecialidadesDoCatalogoAsync();
        var profissional = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional(Medica.Nome, Medica.Conselho, Medica.NumeroNoConselho, Medica.UfDoConselho, Medica.Cbo, "Clínica geral", quemRecebe))).Valor;
        var guia = (await a.Servico<IServicoDeGuias>().CriarAsync(new DadosDaGuia(TipoDeGuia.Consulta, convenio, paciente, "Paciente Teste Repasse", "0001234500", new DateOnly(2027, 6, 30),
            new DateOnly(2026, 10, 5), Medica, null, null, [("10101012", null, 1)], null, TipoDeConsulta.Primeira))).Valor;
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(guia)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 10, 20), [new BaixaDeGuia(guia, "P-1")]))).Sucesso.Should().BeTrue();

        // Regras: o que falta e o que o motor recusa voltam junto do campo da tela.
        var opcoes = await Tela(a).OpcoesDeRegraAsync();
        opcoes.Profissionais.Should().ContainSingle().Which.Should().Be(new OpcaoDeLista(profissional, "Dra. Exemplo Repasse", null), "v95: sem especialidade");
        var emBranco = await Tela(a).IncluirRegraAsync(new RegraDeRepasseInformada(null, null, null, TipoDeRepasse.ValorFixo, null, null, null));
        emBranco.Ok.Should().BeFalse();
        emBranco.Mensagem.Should().Be("Nada foi gravado. Corrija os 4 campos marcados.");
        emBranco.Erros.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["Profissional"] = "Escolha o profissional.",
            ["Valor"] = "Informe o valor por procedimento.",
            ["Base"] = "Escolha se o repasse é sobre o faturado ou sobre o recebido.",
            ["VigenteDe"] = "Informe a partir de quando a regra vale.",
        });
        (await Tela(a).IncluirRegraAsync(new RegraDeRepasseInformada(profissional, null, null, TipoDeRepasse.Percentual, 150m, BaseDoRepasse.Faturado, new DateOnly(2026, 1, 1))))
            .Erro("Valor").Should().Be("O percentual de repasse vai até 100%.");
        (await Tela(a).IncluirRegraAsync(new RegraDeRepasseInformada(profissional, null, "12345678", TipoDeRepasse.Percentual, 50m, BaseDoRepasse.Faturado, new DateOnly(2026, 1, 1))))
            .Erro("Procedimento").Should().Contain("não está em nenhuma tabela de preço");
        var incluida = await Tela(a).IncluirRegraAsync(new RegraDeRepasseInformada(profissional, null, null, TipoDeRepasse.Percentual, 60m, BaseDoRepasse.Faturado, new DateOnly(2026, 1, 1)));
        (incluida.Ok, incluida.Mensagem).Should().Be((true, "Regra de repasse cadastrada."));
        (await Tela(a).IncluirRegraAsync(new RegraDeRepasseInformada(profissional, null, null, TipoDeRepasse.Percentual, 70m, BaseDoRepasse.Faturado, new DateOnly(2026, 6, 1))))
            .Erro("VigenteDe").Should().Contain("já tem regra para este alcance");
        var regra = (await Tela(a).RegrasAsync(false)).Should().ContainSingle().Subject;
        regra.Regra.Should().Be("60% do faturado nos convênios e do líquido no particular");

        // Competência e detalhe chegam como o serviço calculou.
        var resumo = await Tela(a).ResumirAsync(2026, 10);
        (resumo.AFechar, resumo.ProfissionaisAFechar).Should().Be((90m, 1));
        var detalhe = await Tela(a).DetalharAsync(profissional, 2026, 10);
        detalhe!.Origens.Should().ContainSingle().Which.Valor.Should().Be(90m);
        (await Tela(a).DetalharAsync(Guid.NewGuid(), 2026, 10)).Should().BeNull();

        // Fechar: sem vencimento o motor nem é chamado; a recusa do motor volta no campo; fechado gera a conta.
        var semVencimento = await Tela(a).FecharAsync(new PedidoDeFechamentoDeRepasse(profissional, 2026, 10, null));
        semVencimento.Erro("Vencimento").Should().Be("Informe o vencimento da conta a pagar.");
        (await Tela(a).FecharAsync(new PedidoDeFechamentoDeRepasse(profissional, 2026, 10, new DateOnly(2026, 11, 1)))).Erro("Vencimento").Should().Contain("antes de hoje");
        (await Tela(a).FecharAsync(new PedidoDeFechamentoDeRepasse(profissional, 2026, 11, new DateOnly(2026, 11, 25)))).Erro("Mes").Should().StartWith("Novembro de 2026 ainda não terminou");
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(0);
        var fechado = await Tela(a).FecharAsync(new PedidoDeFechamentoDeRepasse(profissional, 2026, 10, new DateOnly(2026, 11, 25)));
        (fechado.Ok, fechado.Mensagem).Should().Be((true, "Repasse fechado. A conta a pagar foi gerada."));
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.Origem == CDML.Dominio.Financeiro.OrigemDoTitulo.Repasse)).ValorTotal.Should().Be(90m);
        (await Tela(a).FecharAsync(new PedidoDeFechamentoDeRepasse(profissional, 2026, 10, new DateOnly(2026, 11, 25)))).Erro("Mes").Should().Contain("já foi fechado");
        (await Tela(a).DetalharAsync(profissional, 2026, 10))!.Situacao.Should().Be(SituacaoDoRepasse.Fechado);

        // Estornar: o motivo é obrigatório; estornado, o repasse volta a fechar e a conta sai junto.
        var fechamentoId = (await Tela(a).DetalharAsync(profissional, 2026, 10))!.Fechamento!.FechamentoId;
        (await Tela(a).EstornarAsync(fechamentoId, " ")).Erro("Motivo").Should().Be("Diga o motivo de reabrir o mês: fica na trilha, junto do fechamento.");
        var estornado = await Tela(a).EstornarAsync(fechamentoId, "Fechado com a regra errada");
        (estornado.Ok, estornado.Mensagem).Should().Be((true, "Fechamento estornado. A conta a pagar foi cancelada e o repasse voltou a fechar."));
        (await Tela(a).EstornarAsync(fechamentoId, "De novo")).Erro("Fechamento").Should().Contain("já foi reaberto");
        var aberto = await Tela(a).DetalharAsync(profissional, 2026, 10);
        (aberto!.Situacao, aberto.Estornados.Count).Should().Be((SituacaoDoRepasse.AFechar, 1));
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.Origem == CDML.Dominio.Financeiro.OrigemDoTitulo.Repasse)).Cancelado.Should().BeTrue();

        // Encerrar: a data é obrigatória; a regra encerrada sai da lista das vigentes e continua na completa.
        (await Tela(a).EncerrarRegraAsync(regra.RegraId, null)).Erro("VigenteAte").Should().Be("Informe o último dia em que a regra vale.");
        (await Tela(a).EncerrarRegraAsync(regra.RegraId, new DateOnly(2025, 6, 30))).Erro("VigenteAte").Should().Contain("vale desde 01/01/2026");
        var encerrada = await Tela(a).EncerrarRegraAsync(regra.RegraId, new DateOnly(2026, 10, 31));
        (encerrada.Ok, encerrada.Mensagem).Should().Be((true, "Regra encerrada. O que já foi fechado não muda."));
        (await Tela(a).RegrasAsync(false)).Should().BeEmpty();
        (await Tela(a).RegrasAsync(true)).Should().ContainSingle().Which.VigenteAte.Should().Be(new DateOnly(2026, 10, 31));
    }
}
