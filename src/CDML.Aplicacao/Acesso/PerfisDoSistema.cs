using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Integracoes;
using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Acesso;

/// <summary>O que uma permissão é, para decidir quem a recebe de partida.</summary>
public enum NaturezaDaPermissao
{
    /// <summary>Operação da clínica: o Gerente recebe sozinho, inclusive a de módulo que ainda vai chegar.</summary>
    Operacao,

    /// <summary>Configuração sensível ou integração: do Master; ele pode dar a outra pessoa, uma a uma.</summary>
    ConfiguracaoSensivel,

    /// <summary>Administrar usuários, perfis e permissões: só o perfil Master, e não se dá a mais ninguém.</summary>
    AdministracaoDeAcessos,
}

/// <summary>
/// A classificação das permissões, num lugar só (decisões do dono, 15/11/2026: o Gerente faz toda a operação, inclusive
/// configurar o financeiro; o Master, além disso, administra acessos e as integrações que mandam mensagem a paciente). A regra é por EXCEÇÃO: toda permissão é de
/// operação, salvo as listadas aqui. Assim a de um módulo novo chega ao Gerente sem ninguém lembrar; a de administração
/// nova precisa entrar nesta lista, e o teste <c>ClassificacaoDasPermissoesTests</c> mostra a lista inteira para quem
/// revisa o PR.
/// </summary>
public static class ClassificacaoDasPermissoes
{
    /// <summary>Módulos inteiros de administração de acessos: toda permissão "Acessos.*".</summary>
    public static readonly IReadOnlySet<string> ModulosDeAdministracaoDeAcessos = new HashSet<string>(StringComparer.Ordinal) { "Acessos" };

    /// <summary>
    /// O que manda mensagem a paciente (envio a terceiro, decisão da direção pela LGPD). Integracoes.Configurar: o e-mail
    /// de envio e o WhatsApp oficial. Cobranca.ConfigurarRegua: ligar a régua que manda e-mail a paciente. A configuração
    /// do financeiro (Financeiro.Configurar: alçada, PIX, recibo, feriados, plano de contas) saiu daqui em 15/11/2026: é
    /// operação da gerência, e o Gerente a recebe (docs/decisoes/moldura-e-perfis.md).
    /// </summary>
    public static readonly IReadOnlySet<string> ConfiguracaoSensivel = new HashSet<string>(StringComparer.Ordinal)
    {
        PermissoesDasIntegracoes.Configurar,
        PermissoesDaCobranca.ConfigurarRegua,
        // Emitir documento em nome do profissional (dono, 26/11/2026): do Master; o Gerente não emite.
        Consultorio.PermissoesDoConsultorio.EmitirEmNome,
        // v113: a situação do sistema e a caixa de erros são do suporte: nascem só no Master (o Gerente não recebe de partida).
        Gestao.PermissoesDaGestao.VerSituacao,
        // Ver o consultório de todos (Consultorio.VerTodos) saiu daqui em 19/11/2026 (decisão do dono): a gestão (Master e
        // Gerente) vê o consultório inteiro, só leitura, e NUNCA assina como profissional (GestaoNaoAssina). Ligar usuário a
        // profissional continua só do Master.
    };

    public static NaturezaDaPermissao Natureza(string codigo)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        if (ModulosDeAdministracaoDeAcessos.Contains(codigo.Split('.')[0]))
        {
            return NaturezaDaPermissao.AdministracaoDeAcessos;
        }

        return ConfiguracaoSensivel.Contains(codigo) ? NaturezaDaPermissao.ConfiguracaoSensivel : NaturezaDaPermissao.Operacao;
    }

    /// <summary>Verdadeiro para o que só o Master tem de partida (administração de acessos e configuração sensível).</summary>
    public static bool EhAdministracao(string codigo) => Natureza(codigo) != NaturezaDaPermissao.Operacao;

    /// <summary>Verdadeiro para o que NUNCA sai do Master: nem perfil nem pessoa recebem.</summary>
    public static bool SoDoMaster(string codigo) => Natureza(codigo) == NaturezaDaPermissao.AdministracaoDeAcessos;
}

/// <summary>
/// Uma permissão que passou a ser de partida de um perfil DEPOIS de a instalação já conhecê-la (uma mudança de
/// classificação). A preparação do acesso a entrega ao perfil uma vez só, pela <see cref="Chave"/>, que fica guardada
/// entre as permissões conhecidas; se o Master a tirar depois, ela continua tirada.
/// </summary>
public sealed record AjusteDePartida(string Chave, PerfilDePartida Partida, string Permissao, string Motivo);

/// <summary>
/// Os perfis com que toda clínica começa e o que cada um recebe de partida. Quem decide é a permissão (nunca o nome do
/// perfil): a preparação do acesso, a tela de acessos e a prévia "ver como" leem daqui.
/// </summary>
public static class PerfisDoSistema
{
    /// <summary>Os perfis de partida, na ordem em que a tela os mostra (o Master vem antes, à parte).</summary>
    public static readonly IReadOnlyList<(string Nome, PerfilDePartida Partida)> DePartida =
    [
        (Perfil.NomeGerente, PerfilDePartida.Gerente),
        (Perfil.NomeFinanceiro, PerfilDePartida.Financeiro),
        (Perfil.NomeRecepcao, PerfilDePartida.Recepcao),
        (Perfil.NomeProfissional, PerfilDePartida.Profissional),
        (Perfil.NomeEnfermagem, PerfilDePartida.Enfermagem),
        (Perfil.NomePainelDeChamada, PerfilDePartida.PainelDeChamada),
    ];

    /// <summary>
    /// As mudanças de classificação que uma instalação já existente precisa receber uma vez. Instalação nova não precisa:
    /// o perfil nasce do catálogo, já com tudo.
    /// </summary>
    public static readonly IReadOnlyList<AjusteDePartida> Ajustes =
    [
        new("Ajuste.2026-11-15.GerenteConfiguraOFinanceiro", PerfilDePartida.Gerente, PermissoesDoFinanceiro.Configurar,
            "O Gerente passa a configurar o financeiro (decisão do dono, 15/11/2026)."),
        new("Ajuste.2026-11-19.GerenteVeOConsultorio", PerfilDePartida.Gerente, Consultorio.PermissoesDoConsultorio.VerTodos,
            "O Gerente vê o consultório de todos, só leitura, sem assinar (decisão do dono, 19/11/2026; B49)."),
        new("Ajuste.2026-12-01.RecepcaoAnexaExames", PerfilDePartida.Recepcao, Consultorio.PermissoesDoConsultorio.Anexar,
            "A recepção anexa os exames que o paciente traz, ao agendar e na Recepção do dia (v100, dono 01/12/2026)."),
        new("Ajuste.2026-12-05.RecepcaoAjustaOValor", PerfilDePartida.Recepcao, Recepcao.PermissoesDaRecepcao.AjustarValorDoAtendimento,
            "Por ordem do dono de 05/12/2026 (v114), a recepção ajusta o valor do atendimento, com o motivo."),
        new("Ajuste.2026-12-05.RecepcaoDaDesconto", PerfilDePartida.Recepcao, Recepcao.PermissoesDaRecepcao.DarDesconto,
            "Por ordem do dono de 05/12/2026 (v114), a recepção dá desconto no balcão, com o motivo."),
        new("Ajuste.2026-12-05.RecepcaoCobraForaDaTabela", PerfilDePartida.Recepcao, Recepcao.PermissoesDaRecepcao.CobrarForaDaTabela,
            "Por ordem do dono de 05/12/2026 (v114), a recepção cobra fora da tabela no balcão, com o motivo."),
    ];

    /// <summary>
    /// Se o perfil de partida recebe a permissão quando ela aparece (ou quando o perfil nasce). O Gerente recebe toda a
    /// de operação; os outros, a que os declara em <see cref="PermissaoAttribute.PerfisDePartida"/>, menos a administração de acessos.
    /// </summary>
    public static bool Recebe(PerfilDePartida partida, PermissaoDeclarada permissao)
    {
        ArgumentNullException.ThrowIfNull(permissao);
        if (partida == PerfilDePartida.Nenhum || ClassificacaoDasPermissoes.SoDoMaster(permissao.Codigo))
        {
            return false;
        }

        return partida == PerfilDePartida.Gerente
            ? ClassificacaoDasPermissoes.Natureza(permissao.Codigo) == NaturezaDaPermissao.Operacao
            : permissao.PerfisDePartida.HasFlag(partida);
    }

    /// <summary>As permissões com que o perfil de partida nasce hoje, pelo catálogo.</summary>
    public static IReadOnlyList<string> PermissoesDePartida(PerfilDePartida partida, CatalogoDePermissoes catalogo)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        return catalogo.Todas.Where(p => Recebe(partida, p)).Select(p => p.Codigo).ToList();
    }

    /// <summary>A frase da tela de acessos: o que quem usa o perfil vê.</summary>
    public static string OQueVe(PerfilDePartida partida, bool todasAsPermissoes) => todasAsPermissoes
        ? "Tudo, e é o único que administra usuários, perfis e permissões e as integrações de e-mail e WhatsApp."
        : partida switch
        {
            PerfilDePartida.Gerente => "Toda a operação, inclusive a configuração do financeiro (alçada, PIX, recibo, feriados). Não administra acessos nem as integrações de e-mail e WhatsApp.",
            PerfilDePartida.Financeiro => "O financeiro e o faturamento de convênios: contas, caixa, conciliação, fechamento, guias, autorizações, lotes e glosas.",
            PerfilDePartida.Recepcao => "Pacientes, agenda, a chegada do dia e o recebimento do particular no balcão. Só o valor da cobrança dela e os recebimentos que ela fez hoje: nenhum saldo nem relatório.",
            PerfilDePartida.Profissional => "A própria agenda do dia, só para ler. Nem recepção nem dinheiro.",
            PerfilDePartida.Enfermagem => "A sala de procedimentos (registra o que fez, com o COREN), as pendências e o treinamento. Nem dinheiro nem a evolução do médico.",
            PerfilDePartida.PainelDeChamada => "Só o painel de chamada da TV da sala de espera: primeiro nome, inicial e sala. Nada mais.",
            _ => "Perfil criado pela clínica: vê o que as permissões marcadas abaixo liberam.",
        };
}
