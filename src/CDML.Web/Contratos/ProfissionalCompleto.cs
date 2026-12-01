using CDML.Aplicacao.Cadastros.Profissionais;

namespace CDML.Web.Contratos;

/// <summary>O que o "Cadastrar" (ou o "Salvar" das abas) devolveu: a frase, o que foi gravado e, na recusa, o passo que recusou.</summary>
/// <param name="PassoQueRecusou">O passo para a tela abrir; os erros vêm em <see cref="ResultadoDaAcao.Erros"/>, com o nome do campo do passo.</param>
public sealed record CadastroDoProfissionalGravado(ResultadoDaAcao Acao, ProfissionalCompletoGravado? Gravado, PassoDoProfissional? PassoQueRecusou);

/// <summary>
/// A Equipe e o cadastro do profissional completo (rodada v88). Ler pede Faturamento.Ver (o Master também lê); gravar, as
/// permissões de cada passo (Faturamento.Configurar, Recepção.ConfigurarAgenda, Acesso.Gerenciar). Tudo numa transação.
/// </summary>
public interface IProfissionalCompletoNaTela
{
    Task<IReadOnlyList<MembroDaEquipe>> EquipeAsync(bool incluirInativos, CancellationToken ct = default);

    Task<ProfissionalParaEditar?> LerAsync(Guid profissionalId, CancellationToken ct = default);

    Task<IReadOnlyList<GradeParaCopiar>> GradesParaCopiarAsync(CancellationToken ct = default);

    /// <summary>Nulo para quem não administra acessos: o passo Acesso não aparece.</summary>
    Task<OpcoesDoAcesso?> OpcoesDoAcessoAsync(CancellationToken ct = default);

    [Ligacoes.Grava]   // grava e devolve um dado (GravacoesDosContratosTests)
    Task<CadastroDoProfissionalGravado> SalvarAsync(DadosDoProfissionalCompleto dados, CancellationToken ct = default);

    /// <summary>v89, Nova pessoa sem atendimento (recepção, financeiro…): cria o acesso. Erros nos campos Nome, Email e Perfil.</summary>
    [Ligacoes.Grava]   // grava e devolve um dado (GravacoesDosContratosTests)
    Task<(ResultadoDaAcao Acao, AcessoCriado? Criado)> CriarAcessoAsync(string nome, string? email, Guid? perfilId, CancellationToken ct = default);
}
