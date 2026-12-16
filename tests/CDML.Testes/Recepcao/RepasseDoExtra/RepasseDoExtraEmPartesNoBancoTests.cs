using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v120, num PostgreSQL de verdade com dados fictícios: o extra do atendimento recebido em mais de um recibo e um procedimento marcado
/// entre eles e depois. O recibo sem item novo é a continuação do anterior: o dinheiro dele não vai para o procedimento marcado depois.
/// </summary>
public class RepasseDoExtraEmPartesNoBancoTests
{
    private const string Curativo = "90000025";
    private const string Pontos = "90000033";
    private const string Exame = "90000041";

    /// <summary>A recepção acrescenta um procedimento no balcão, como a tela faz (nasce ou cresce a conta do extra).</summary>
    private static async Task MarcarProcedimentoAsync(AmbienteComBanco a, Guid ag, string codigo, string descricao, decimal valor)
    {
        a.Relogio.Hora = a.Relogio.Hora.AddMinutes(20);
        var banco = a.Banco();
        banco.Add(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, codigo, null, descricao, valor, new DateOnly(2026, 1, 1), new Autor(null, "Gestora Exemplo"), a.Relogio.Agora));
        await banco.SaveChangesAsync();
        var servico = a.Servico<IServicoDosProcedimentosNoBalcao>();
        var opcao = (await servico.PrepararAsync(ag))!.Opcoes.Single(o => o.Codigo == codigo).Id;
        var r = await servico.AcrescentarAsync(new AcrescimoInformado(ag, opcao, 1));
        r.Sucesso.Should().BeTrue(r.Mensagem);
    }

    private static async Task ReceberAsync(AmbienteComBanco a, Guid ag, decimal valor)
    {
        a.Relogio.Hora = a.Relogio.Hora.AddMinutes(1);
        var r = await a.Servico<IServicoDoBalcao>().ReceberAsync(Pagamento(ag, new ParteInformada(FormaNoBalcao.Dinheiro, valor)));
        r.Sucesso.Should().BeTrue(r.Mensagem);
    }

    [FatoComBanco]
    public async Task Recibo_do_extra_sem_item_novo_nao_passa_dinheiro_para_o_procedimento_marcado_depois()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = c.Agendamento;
        await ReceberAsync(a, ag, 350m);
        async Task MarcarEReceberAsync(string codigo, string descricao, decimal valor)
        {
            await MarcarProcedimentoAsync(a, ag, codigo, descricao, valor);
            await ReceberAsync(a, ag, valor);
        }

        await MarcarEReceberAsync(Curativo, "Curativo simples", 100m);
        await MarcarEReceberAsync(Pontos, "Retirada de pontos", 200m);

        // O primeiro recibo do extra é estornado e recebido de novo: um recibo do extra sem procedimento novo.
        var primeiro = await a.Banco().Set<RecebimentoNoBalcao>().Where(r => r.Valor == 100m).Select(r => r.Id).SingleAsync();
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. DaRecepcao], Guid.NewGuid());
        a.Relogio.Hora = a.Relogio.Hora.AddMinutes(1);
        var estorno = await a.Servico<IServicoDoBalcao>().EstornarAsync(primeiro, "Forma errada (fictício)");
        estorno.Sucesso.Should().BeTrue(estorno.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        await ReceberAsync(a, ag, 100m);

        await MarcarEReceberAsync(Exame, "Eletro fictício", 300m);
        (await a.Servico<CDML.Aplicacao.Recepcao.IServicoDoAtendimento>().MarcarAtendidoAsync(ag)).Sucesso.Should().BeTrue();

        a.Usuario.Entrar("Renata Gestora", UsuarioFalso.TodasAsPermissoes);
        var repasses = a.Servico<IServicoDeRepasses>();
        foreach (var (codigo, percentual) in new[] { ((string?)null, 30m), (Curativo, 50m), (Pontos, 50m), (Exame, 10m) })
        {
            var regra = await repasses.IncluirRegraAsync(new NovaRegraDeRepasse(c.Profissional, null, codigo, TipoDeRepasse.Percentual, percentual, BaseDoRepasse.Recebido,
                new DateOnly(2026, 1, 1), OrigemDaRegra.Particular));
            regra.Sucesso.Should().BeTrue(regra.Mensagem);
        }

        var previa = (await repasses.CalcularPreviaAsync(c.Profissional, 2026, 11))!;
        // Consulta 350 a 30%; o que foi recebido do curativo e dos pontos (200 + 100) a 50%; o exame de depois (300) a 10%, só o dele.
        previa.Producao.Sum(l => l.ValorBase).Should().Be(950m);
        previa.Producao.Sum(l => l.Valor).Should().BeApproximately(105m + 150m + 30m, 0.01m, "o recibo sem item novo não passa dinheiro para o exame marcado depois");
        previa.ParticularDeFora.Should().BeEmpty();
    }
}
