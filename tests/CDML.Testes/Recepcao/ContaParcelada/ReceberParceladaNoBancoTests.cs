using CDML.Aplicacao.Recepcao;
using CDML.Dominio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Recepcao.ContaParcelada;

/// <summary>v114: o balcão recebe a conta que o financeiro parcelou, uma parcela de cada vez, na ordem.</summary>
public class ReceberParceladaNoBancoTests
{
    [FatoComBanco]
    public async Task O_balcao_recebe_uma_parcela_de_cada_vez_e_a_linha_so_fica_paga_na_ultima()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        ComoRecepcao(a);
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        var banco = a.Banco();
        var chave = ServicoDoBalcao.ChaveDoAtendimento(id);
        var antiga = await banco.Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.ChaveDeOrigem == chave);
        var autor = new Autor(Guid.NewGuid(), "Gestora Exemplo");
        antiga.Cancelar("Parcelada pelo financeiro (fictício)", autor, a.Relogio.Agora);
        antiga.LiberarChaveDeOrigem();
        await banco.SaveChangesAsync();
        banco.Add(Titulo.Criar(NaturezaDoTitulo.Receber, c.Paciente, "Consulta parcelada (fictícia)", null, c.Categoria, Hoje,
            [new ParcelaPlanejada(100m, Hoje, Hoje), new ParcelaPlanejada(180m, Hoje.AddDays(30), Hoje.AddDays(30))], null, null, OrigemDoTitulo.Atendimento, autor, a.Relogio.Agora, chave));
        await banco.SaveChangesAsync();
        var balcao = a.Servico<IServicoDoBalcao>();
        async Task<bool> PagaNaLinhaAsync() => (await a.Servico<IConsultasDaRecepcao>().AgendamentoAsync(id))!.Pago;

        var primeira = (await balcao.CobrancaAsync(id))!;
        (primeira.Impedimento, primeira.EmAberto).Should().Be(((string?)null, 100m));
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Pix, 100m));
        (await PagaNaLinhaAsync()).Should().BeFalse("falta a segunda parcela");

        var segunda = (await balcao.CobrancaAsync(id))!;
        (segunda.Impedimento, segunda.EmAberto).Should().Be(((string?)null, 180m));
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Pix, 80m), new ParteInformada(FormaNoBalcao.CartaoDeDebito, 100m));
        (await PagaNaLinhaAsync()).Should().BeTrue();
        (await ContaUnicaAsync(a, id)).Should().Be((280m, 280m));

        // Revisão da Qualidade: a parcelada também devolve parte, de uma parcela por vez.
        ComoGestora(a);
        var ultimo = await a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().OrderByDescending(r => r.Numero).FirstAsync();
        var devolvida = await a.Servico<IServicoDoBalcao>().DevolverParteAsync(new DevolucaoParcial(ultimo.Id, 80m, FormaNoBalcao.Pix, "Troca de tabela (fictício)", Guid.NewGuid()));
        devolvida.Sucesso.Should().BeTrue(devolvida.Mensagem);
        (await ContaUnicaAsync(a, id)).Should().Be((200m, 200m));
    }
}
