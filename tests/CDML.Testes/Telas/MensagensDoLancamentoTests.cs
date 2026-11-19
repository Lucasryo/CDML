using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Ligacoes;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>B12 (v13): valor negativo e data que não existe não dizem "Informe…", como se o campo estivesse vazio.</summary>
public class MensagensDoLancamentoTests : ContextoDasTelas
{
    [Fact]
    public void Data_que_nao_existe_diz_que_nao_reconheceu_mesmo_com_o_erro_da_tela()
    {
        DateOnly? valor = null;
        var c = RenderComponent<CampoData>(p => p.Add(x => x.Rotulo, "Vencimento").Add(x => x.Id, "venc").Add(x => x.Erro, "Informe o vencimento.")
            .Add(x => x.ValorChanged, v => valor = v));
        c.Find("#venc").Change("31/02/2026");
        valor.Should().BeNull();
        c.Find("#venc-erro").TextContent.Should().Contain("Data não reconhecida");
    }

    [Fact]
    public async Task Valor_negativo_diz_que_tem_de_ser_maior_que_zero()
    {
        var ligacao = new ContasAReceberSobreOMotor(null!, null!, null!, null!, null!, null!, null!);
        var r = await ligacao.CriarAsync(new ComandoDeNovoTitulo(Guid.NewGuid(), "Exemplo", null, -150m, new DateOnly(2026, 12, 10), Guid.NewGuid(), Guid.NewGuid()));
        r.Erro(nameof(ComandoDeNovoTitulo.Valor)).Should().Be("O valor tem de ser maior que zero.");
        var vazio = await ligacao.CriarAsync(new ComandoDeNovoTitulo(Guid.NewGuid(), "Exemplo", null, null, new DateOnly(2026, 12, 10), Guid.NewGuid(), Guid.NewGuid()));
        vazio.Erro(nameof(ComandoDeNovoTitulo.Valor)).Should().Be("Informe o valor.");
    }
}
