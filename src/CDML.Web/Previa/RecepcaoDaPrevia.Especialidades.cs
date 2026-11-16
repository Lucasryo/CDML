using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>
/// As especialidades e os exames na prévia: a semente usa o MESMO catálogo inicial que a clínica carrega na primeira
/// configuração (CatalogoInicialDaClinica.json), pela mesma conta (Planejar). Os profissionais fictícios escolhem dele.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public IEspecialidadesNaTela Especialidades(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new EspecialidadesSobreOMotor(new ServicoDeEspecialidades(dados, usuario, relogio));
    }

    /// <summary>O catálogo inteiro (11 especialidades e 16 exames), como a ação "Carregar o catálogo inicial" faria num banco vazio.</summary>
    private static void SemearCatalogo(DadosEmMemoria d, Autor autor, DateTimeOffset agora)
    {
        var plano = CatalogoInicialDaClinica.Padrao.Planejar([], []);
        var ordem = 10;
        foreach (var e in plano.EspecialidadesNovas)
        {
            d.Por(EspecialidadeDaClinica.Criar(e.Nome, e.Profissional, ordem, autor, agora));
            ordem += 10;
        }

        foreach (var x in plano.ExamesNovos)
        {
            d.Por(CatalogoInicialDaClinica.TipoDe(x, autor, agora));
        }
    }

    /// <summary>O tipo do catálogo pelo nome (a semente da agenda marca exames com ele).</summary>
    private static TipoDeAtendimentoDaAgenda DoCatalogo(DadosEmMemoria d, string nome) =>
        d.Ler<TipoDeAtendimentoDaAgenda>().Single(t => t.Nome == nome);
}
