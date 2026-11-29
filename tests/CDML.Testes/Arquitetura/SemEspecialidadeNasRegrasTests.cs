using System.Text.RegularExpressions;
using FluentAssertions;

namespace CDML.Testes.Arquitetura;

/// <summary>
/// v95, adendo 3 do dono (29/11/2026): "Retirar todo vínculo de especialidade, vamos ter somente profissionais e tipos de serviços".
/// Nenhum serviço de Aplicação injeta ou consulta o cadastro de especialidades (EspecialidadeDaClinica, ProfissionalDaEspecialidade,
/// EscolhaDeEspecialidade, IServicoDeEspecialidades). O que ainda sobra é legado, listado aqui com dono e motivo; a lista só diminui.
/// Arquivo novo que volte a ler especialidade reprova. Sai um arquivo da lista quando ele para de ler (o teste avisa, sem reprovar, para
/// não travar o merge entre as frentes).
/// </summary>
public partial class SemEspecialidadeNasRegrasTests
{
    /// <summary>O legado que ainda lê o cadastro de especialidades, com o dono e o motivo.</summary>
    private static readonly Dictionary<string, string> Legado = new(StringComparer.Ordinal)
    {
        // O próprio cadastro antigo (sem tela desde a v95): fica para a limpeza dos dados e para os dados antigos.
        ["Cadastros/Especialidades/CatalogoInicialDaClinica.cs"] = "Financeiro: o catálogo inicial antigo; sem tela.",
        ["Cadastros/Especialidades/ContratosDasEspecialidades.cs"] = "Financeiro: os contratos do cadastro antigo; sem tela.",
        ["Cadastros/Especialidades/EscolhaDeEspecialidade.cs"] = "Financeiro: a conferência do nome no cadastro antigo; sai quando ninguém chamar.",
        ["Cadastros/Especialidades/LigacaoAutomaticaDasEspecialidades.cs"] = "Financeiro: a ligação da v89 que roda na partida; sem efeito em tela.",
        ["Cadastros/Especialidades/ServicoDeEspecialidades.cs"] = "Financeiro: o serviço do cadastro antigo (a limpeza da v95 o usa).",
        ["Recepcao/RegistroDaRecepcao.cs"] = "Clínica: só registra o serviço antigo na injeção; nenhuma regra o chama.",
        // Saem na v95 pelo ramo financeiro/v95 (CONTRATOS-v95 §2 a §5); na base 6eba974e ainda leem.
        ["Cadastros/Servicos/ServicoDosServicosEPrecos.cs"] = "Financeiro: sai na v95 (Novo serviço sem especialidade).",
        ["Faturamento/Servicos/ServicoDeCadastrosDoFaturamento.cs"] = "Financeiro: sai na v95 (cadastro do profissional sem conferir especialidade).",
        ["Implantacao/ImportacaoPorPlanilha.cs"] = "Financeiro: sai na v95 (importador com a especialidade opcional, só agrupa).",
        ["Recepcao/ContaDoAgendamento.cs"] = "Financeiro: sai na v95 (preço por tipo + convênio + exceção do profissional).",
        ["Recepcao/ServicoDaTabelaDoParticular.cs"] = "Financeiro: sai na v95 (tabela sem especialidade).",
        // Migração de dados da v95 (financeiro/v95): sai depois da limpeza na produção.
        ["Cadastros/Servicos/ServicosSemEspecialidade.cs"] = "Financeiro: conversão de partida (preço por especialidade vira tipo); sai depois da limpeza.",
        ["Cadastros/Servicos/LimpezaDasEspecialidades.cs"] = "Financeiro: o comando de limpeza (desliga vínculos e desativa especialidades); sai depois de rodar na produção.",
        ["Recepcao/RegraDoRetorno.cs"] = "Clínica/Financeiro: o retorno grátis saiu; sobra o que o preço antigo do Financeiro chama, apagado no merge da v95.",
    };

    [GeneratedRegex(@"\b(EspecialidadeDaClinica|ProfissionalDaEspecialidade|EscolhaDeEspecialidade|IServicoDeEspecialidades)\b")]
    private static partial Regex CadastroDeEspecialidades();

    [Fact]
    public void Nenhum_servico_de_Aplicacao_fora_do_legado_le_o_cadastro_de_especialidades()
    {
        var aplicacao = Path.Combine(Raiz(), "src", "CDML.Aplicacao");
        var leem = Directory.EnumerateFiles(aplicacao, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => CadastroDeEspecialidades().IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(aplicacao, f).Replace(Path.DirectorySeparatorChar, '/'))
            .ToList();

        leem.Where(f => !Legado.ContainsKey(f)).Should().BeEmpty(
            "nenhuma regra lê especialidade (adendo 3 da v95): preço, Agendar, repasse, RDO, portal, retorno e importador usam profissional e tipo de atendimento");
    }

    [Fact]
    public void A_agenda_e_o_retorno_nao_estao_no_legado()
    {
        // A prova do contrário do teste de cima: os serviços da Clínica que liam especialidade na v94 não podem voltar à lista.
        foreach (var arquivo in new[]
                 {
                     "Recepcao/ConsultasDaRecepcao.cs", "Recepcao/ConsultasDaRecepcao.Agenda.cs", "Recepcao/ServicoDaAgenda.cs", "Recepcao/ServicoDaMesa.cs",
                     "Recepcao/ServicoDasPendencias.Retornos.cs", "Recepcao/Retencao/ServicoDaRetencao.cs", "Portal/ServicoDoPortalDoPaciente.cs",
                     "Cadastros/Profissionais/ServicoDoProfissionalCompleto.cs",
                 })
        {
            Legado.Should().NotContainKey(arquivo);
            CadastroDeEspecialidades().IsMatch(File.ReadAllText(Path.Combine(Raiz(), "src", "CDML.Aplicacao", arquivo))).Should().BeFalse($"{arquivo} não lê especialidade");
        }
    }

    private static string Raiz()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln")))
        {
            raiz = raiz.Parent;
        }

        raiz.Should().NotBeNull("o teste roda dentro do repositório");
        return raiz!.FullName;
    }
}
