using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Modelos;
using CDML.Dominio.Consultorio;
using FluentAssertions;

namespace CDML.Testes.Consultorio.V8;

/// <summary>
/// Os modelos de evolução por especialidade (fase 2 da nova evolução): o catálogo é dado versionado, com um modelo para cada
/// uma das 12 especialidades do cadastro, os campos próprios e os comuns. Campos clínicos: revisão clínica pendente.
/// </summary>
public class CatalogoDeModelosDeEvolucaoTests
{
    private static readonly CatalogoDeModelosDeEvolucao Catalogo = CatalogoDeModelosDeEvolucao.Padrao;

    [Fact]
    public void Tem_um_modelo_para_cada_especialidade_do_cadastro_com_os_campos_comuns()
    {
        var doCadastro = CatalogoInicialDaClinica.Padrao.Especialidades.Select(e => e.Nome).ToList();
        Catalogo.Modelos.Select(m => m.Especialidade).Should().BeEquivalentTo(doCadastro, "as 12 especialidades do cadastro");
        Catalogo.Versao.Should().BeGreaterThan(0);
        foreach (var m in Catalogo.Modelos)
        {
            m.Nome.Should().Be($"Evolução · {m.Especialidade}");
            m.Campos.Select(c => c.Rotulo).Should().EndWith(["Há quanto tempo", "Exame físico", "Conduta"], "os comuns vêm depois dos próprios");
            m.Campos.Count.Should().BeLessThanOrEqualTo(ModeloDeFicha.CamposMaximos);
        }

        Catalogo.Da("Pediatria")!.Campos.Select(c => c.Rotulo).Should().Contain(["Peso", "Altura", "Perímetro cefálico"]);
        Catalogo.Da("endocrinologia")!.Campos.Select(c => c.Rotulo).Should().Contain(["IMC", "Glicemia"], "sem diferença de maiúsculas");
        Catalogo.Da("Ginecologia")!.Campos.Select(c => c.Rotulo).Should().Contain("DUM");
        Catalogo.Da("Dermatologia")!.Campos.Should().Contain(c => c.Rotulo.StartsWith("Lesões", StringComparison.Ordinal));
        Catalogo.Da("Cardiologia").Should().BeNull("o que não está no catálogo não tem modelo");
    }

    [Fact]
    public void O_id_do_modelo_do_catalogo_e_estavel_e_muda_com_a_versao()
    {
        var pediatria = Catalogo.Da("Pediatria")!;
        CatalogoDeModelosDeEvolucao.IdDe(Catalogo.Versao, "pediatria ").Should().Be(pediatria.Id);
        CatalogoDeModelosDeEvolucao.IdDe(Catalogo.Versao + 1, "Pediatria").Should().NotBe(pediatria.Id);
        Catalogo.PorId(pediatria.Id).Should().Be(pediatria);
    }

    [Fact]
    public void Juntar_poe_os_12_na_lista_e_sugere_o_da_especialidade_sem_repetir_o_ja_gravado()
    {
        var gravadoDaPediatria = new ModeloDeFichaNaTela(Guid.NewGuid(), UsoDoModeloDeFicha.Evolucao, "Evolução · Pediatria", "Pediatria", false, []);
        var anamnese = new ModeloDeFichaNaTela(Guid.NewGuid(), UsoDoModeloDeFicha.Anamnese, "Primeira consulta", null, true, []);

        var (modelos, sugerido) = Catalogo.Juntar([gravadoDaPediatria, anamnese], new Dictionary<UsoDoModeloDeFicha, Guid> { [UsoDoModeloDeFicha.Anamnese] = anamnese.Id }, "Pediatria");

        modelos.Where(m => m.Uso == UsoDoModeloDeFicha.Evolucao).Should().HaveCount(12, "o gravado ocupa o lugar do da Pediatria");
        sugerido[UsoDoModeloDeFicha.Evolucao].Should().Be(gravadoDaPediatria.Id, "o gravado da especialidade vem escolhido");
        sugerido[UsoDoModeloDeFicha.Anamnese].Should().Be(anamnese.Id, "a anamnese não muda");

        var meu = new ModeloDeFichaNaTela(Guid.NewGuid(), UsoDoModeloDeFicha.Evolucao, "Minha evolução", null, true, []);
        var (_, comOMeu) = Catalogo.Juntar([meu], new Dictionary<UsoDoModeloDeFicha, Guid> { [UsoDoModeloDeFicha.Evolucao] = meu.Id }, "Pediatria");
        comOMeu[UsoDoModeloDeFicha.Evolucao].Should().Be(meu.Id, "o modelo próprio do profissional continua mandando");
    }

    [Fact]
    public void Catalogo_com_especialidade_repetida_ou_tipo_desconhecido_e_recusado()
    {
        using var repetida = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
            """{"versao":1,"modelos":[{"especialidade":"Pediatria","campos":[{"rotulo":"Peso","tipo":"Numero","unidade":"kg"}]},{"especialidade":"pediatria","campos":[{"rotulo":"Altura"}]}]}"""));
        FluentActions.Invoking(() => CatalogoDeModelosDeEvolucao.Ler(repetida)).Should().Throw<InvalidDataException>().WithMessage("*mais de um modelo*");

        using var tipo = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""{"versao":1,"modelos":[{"especialidade":"Pediatria","campos":[{"rotulo":"Curva","tipo":"Grafico"}]}]}"""));
        FluentActions.Invoking(() => CatalogoDeModelosDeEvolucao.Ler(tipo)).Should().Throw<InvalidDataException>().WithMessage("*Texto, SimNao ou Numero*");
    }
}
