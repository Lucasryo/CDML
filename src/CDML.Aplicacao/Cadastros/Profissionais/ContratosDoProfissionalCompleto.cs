using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;

namespace CDML.Aplicacao.Cadastros.Profissionais;

/// <summary>Os passos do cadastro do profissional completo (rodada v88), na ordem do guia e das abas do editar.</summary>
public enum PassoDoProfissional
{
    QuemE = 1,
    Agenda = 2,
    Acesso = 3,
    Valores = 4,
}

/// <summary>O que falta para o profissional atender de ponta a ponta: o selo da lista, que abre a aba que resolve.</summary>
[Flags]
public enum FaltaNoProfissional
{
    Nada = 0,
    Agenda = 1,
    Acesso = 2,
    Preco = 4,
    Repasse = 8,
}

/// <summary>A grade informada no passo Agenda: a duração da consulta, os dias com turno e pausa e o código TUSS da consulta.</summary>
public sealed record AgendaInformada(int DuracaoEmMinutos, IReadOnlyList<TurnoInformado> Turnos, string? ProcedimentoDaConsulta = null);

/// <summary>Como o profissional entra no sistema (passo Acesso, só do Master).</summary>
public enum ComoDarAcesso
{
    /// <summary>Não mexe agora: o selo "Sem acesso" lembra depois.</summary>
    Depois = 0,

    /// <summary>Cria o acesso pelo mesmo serviço do convite de Usuários e acessos (senha provisória mostrada uma vez) e liga.</summary>
    CriarAgora = 1,

    /// <summary>Liga a um usuário que já existe e ainda não é de outro profissional.</summary>
    UsuarioExistente = 2,
}

/// <param name="PerfilId">Ao criar: o perfil (o de Consultório vem marcado na tela).</param>
public sealed record AcessoInformado(ComoDarAcesso Como, string? Email = null, Guid? PerfilId = null, Guid? UsuarioId = null);

/// <summary>Tudo o que o guia (ou as abas do editar) junta. Nulo num passo = não mexe nele.</summary>
/// <param name="ProfissionalId">Nulo: profissional novo.</param>
/// <param name="NaoEOMesmoQue">v111: os cadastros parecidos que quem cadastra disse serem de OUTRA pessoa. Sem isso, o parecido recusa o cadastro novo.</param>
/// <param name="SemAcessoDeProposito">F4: no cadastro novo, o guia escolheu "Profissional sem acesso ao sistema" (o selo não cobra acesso).</param>
public sealed record DadosDoProfissionalCompleto(Guid? ProfissionalId, DadosDoProfissional Quem, AgendaInformada? Agenda = null, AcessoInformado? Acesso = null,
    ValoresDoProfissional? Valores = null, bool SemAcessoDeProposito = false, IReadOnlyList<Guid>? NaoEOMesmoQue = null);

/// <summary>O que o "Cadastrar" gravou. A senha provisória aparece UMA vez (o Master passa pessoalmente).</summary>
public sealed record ProfissionalCompletoGravado(Guid ProfissionalId, string Nome, string? EmailDoAcesso, string? SenhaProvisoria, FaltaNoProfissional Falta);

/// <summary>O profissional aberto no editar: o mesmo conteúdo do guia, em abas.</summary>
/// <param name="EspecialidadesLigadas">v89: as especialidades em que ele foi escolhido em "Quem atende" (além da do cadastro).</param>
public sealed record ProfissionalParaEditar(Guid ProfissionalId, DadosDoProfissional Quem, bool Ativo, AgendaInformada? Agenda, Guid? UsuarioId, string? Usuario,
    FaltaNoProfissional Falta, IReadOnlyList<string>? EspecialidadesLigadas = null);

/// <summary>A grade de outro profissional, para "Copiar de outro profissional".</summary>
public sealed record GradeParaCopiar(Guid ProfissionalId, string Nome, string? Especialidade, string Cbo, AgendaInformada Agenda);

/// <summary>Um perfil para o acesso novo; <paramref name="Consultorio"/> marca o que vem escolhido.</summary>
/// <param name="Partida">v89: o perfil de partida (o cartão "O que faz" da Nova pessoa); Nenhum: criado pela clínica.</param>
/// <param name="OQueVe">A frase do cartão: o que quem usa este perfil vê.</param>
public sealed record PerfilParaOAcesso(Guid PerfilId, string Nome, bool Consultorio, CDML.Dominio.Acesso.PerfilDePartida Partida = CDML.Dominio.Acesso.PerfilDePartida.Nenhum,
    bool Master = false, string? OQueVe = null);

/// <summary>v89: o acesso de quem não atende (recepção, financeiro, gerente…), criado pela Nova pessoa. A senha aparece uma vez.</summary>
public sealed record AcessoCriado(string Nome, string Email, string? SenhaProvisoria);

/// <summary>O que o passo Acesso oferece ao Master: os perfis e os usuários ativos ainda sem profissional.</summary>
public sealed record OpcoesDoAcesso(IReadOnlyList<PerfilParaOAcesso> Perfis, IReadOnlyList<UsuarioParaLigar> UsuariosLivres);

/// <summary>
/// Uma pessoa da Equipe (ADENDO v88: Profissionais + Usuários e acessos numa tela, cada pessoa uma vez). O profissional ligado a
/// um usuário aparece uma vez só, com o selo do que falta; o usuário sem profissional (a recepção) só aparece para o Master.
/// </summary>
/// <param name="Apoio">A segunda linha: o conselho do profissional (v95: sem especialidade), ou o e-mail de quem só tem acesso.</param>
/// <param name="Perfil">O perfil do acesso; nulo sem acesso ou para quem não administra acessos.</param>
public sealed record MembroDaEquipe(Guid? ProfissionalId, Guid? UsuarioId, string Nome, string? Apoio, string? Email, string? Perfil, bool Ativo,
    FaltaNoProfissional? Falta);

/// <summary>
/// O cadastro do profissional completo (dono, 28/11/2026: "a grade e as opções do profissional deveriam vir já no cadastro"). Um
/// lugar só para quem é, a agenda, o acesso e os valores; cada parte continua com o serviço e a permissão dela, e o "Cadastrar"
/// grava tudo numa transação: se um passo recusa, nada fica pela metade.
/// </summary>
public interface IServicoDoProfissionalCompleto
{
    /// <summary>Faturamento.Ver. O que falta a cada profissional ativo (o selo da lista).</summary>
    Task<IReadOnlyDictionary<Guid, FaltaNoProfissional>> FaltasAsync(CancellationToken ct = default);

    /// <summary>
    /// Faturamento.Ver ou Acesso.Gerenciar. A Equipe: os profissionais (com o selo) e, só para o Master, os usuários sem profissional.
    /// Sem <paramref name="incluirInativos"/>, só os ativos.
    /// </summary>
    Task<IReadOnlyList<MembroDaEquipe>> EquipeAsync(bool incluirInativos = false, CancellationToken ct = default);

    /// <summary>Faturamento.Ver. O profissional para as abas do editar; nulo se não existe.</summary>
    Task<ProfissionalParaEditar?> LerAsync(Guid profissionalId, CancellationToken ct = default);

    /// <summary>Faturamento.Ver. As grades dos outros profissionais ativos, para copiar.</summary>
    Task<IReadOnlyList<GradeParaCopiar>> GradesParaCopiarAsync(CancellationToken ct = default);

    /// <summary>Só o Master (Acesso.Gerenciar); para os outros, nulo (o passo não aparece).</summary>
    Task<OpcoesDoAcesso?> OpcoesDoAcessoAsync(CancellationToken ct = default);

    /// <summary>v89, Nova pessoa sem atendimento: o mesmo serviço do convite de Usuários e acessos (só o Master). Campos: nome, email, perfil.</summary>
    Task<Resultado<AcessoCriado>> CriarAcessoAsync(string nome, string? email, Guid? perfilId, CancellationToken ct = default);

    /// <summary>
    /// Grava tudo numa transação. A falha diz o passo no começo do campo ("agenda/turnos", "acesso/email", "quem/numeroNoConselho",
    /// "valores/precoDaConsulta"), para a tela abrir o passo e marcar o campo.
    /// </summary>
    Task<Resultado<ProfissionalCompletoGravado>> SalvarAsync(DadosDoProfissionalCompleto dados, CancellationToken ct = default);
}
