using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Acesso;
using CDML.Dominio.Analise;

namespace CDML.Aplicacao.Analise.Satisfacao;

/// <summary>
/// A permissão da visão Satisfação (v111). Sem perfil de partida: o Master tem todas e o Gerente recebe sozinho toda permissão de
/// operação; Profissional, Recepção, Financeiro e Enfermagem NÃO nascem com ela (o profissional não vê quem escreveu o
/// comentário nesta versão). O Master pode dá-la a outra pessoa em Usuários e acessos.
/// </summary>
public static class PermissoesDaSatisfacao
{
    [Permissao("Satisfação dos pacientes", "ver",
        Descricao = "Ver o NPS, as notas por profissional e os comentários que os pacientes deixaram no portal, com o nome de quem escreveu.")]
    public const string Ver = "Satisfacao.Ver";
}

/// <summary>O NPS de um mês (pelo dia da consulta).</summary>
public sealed record NpsDoMes(int Ano, int Mes, ContaDoNps Conta);

public sealed record NpsDoProfissional(Guid ProfissionalId, string Nome, ContaDoNps Conta);

/// <summary>Um comentário, com quem escreveu (só para quem tem a permissão da Satisfação) e a consulta de que fala.</summary>
public sealed record ComentarioDoPaciente(Guid AvaliacaoId, int Nota, string Texto, DateOnly DataDaConsulta, string Profissional, Guid PacienteId, string Paciente,
    DateTimeOffset RespondidoEm)
{
    public bool NotaBaixa => RegrasDaSatisfacao.NotaBaixa(Nota);
}

public sealed record TermoCitado(string Termo, int Comentarios);

/// <summary>
/// A visão Satisfação de um período (pelo dia da consulta): a conta do NPS, mês a mês, por profissional, os comentários (os de
/// nota baixa primeiro, depois os mais recentes) e os termos mais citados nos comentários do período.
/// </summary>
/// <param name="Pulos">Quantos pacientes abriram a pergunta e escolheram "Agora não" (fora da conta do NPS).</param>
public sealed record PainelDaSatisfacao(DateOnly De, DateOnly Ate, ContaDoNps Conta, int Pulos, IReadOnlyList<NpsDoMes> PorMes,
    IReadOnlyList<NpsDoProfissional> PorProfissional, IReadOnlyList<ComentarioDoPaciente> Comentarios, int TotalDeComentarios, IReadOnlyList<TermoCitado> Termos);

public interface IServicoDaSatisfacao
{
    /// <summary>Quantos comentários a visão lista (os de nota baixa primeiro).</summary>
    public const int ComentariosNaLista = 30;

    /// <summary>O painel do período. Sem a permissão <see cref="PermissoesDaSatisfacao.Ver"/>: falha, sem dado nenhum.</summary>
    Task<Resultado<PainelDaSatisfacao>> LerAsync(DateOnly de, DateOnly ate, CancellationToken ct = default);
}
