using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Financeiro;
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
/// A classificação das permissões, num lugar só (decisão do dono, 15/11/2026: o Gerente faz toda a operação; o Master,
/// além disso, administra acessos, integrações e a configuração da clínica). A regra é por EXCEÇÃO: toda permissão é de
/// operação, salvo as listadas aqui. Assim a de um módulo novo chega ao Gerente sem ninguém lembrar; a de administração
/// nova precisa entrar nesta lista, e o teste <c>ClassificacaoDasPermissoesTests</c> mostra a lista inteira para quem
/// revisa o PR.
/// </summary>
public static class ClassificacaoDasPermissoes
{
    /// <summary>Módulos inteiros de administração de acessos: toda permissão "Acessos.*".</summary>
    public static readonly IReadOnlySet<string> ModulosDeAdministracaoDeAcessos = new HashSet<string>(StringComparer.Ordinal) { "Acessos" };

    /// <summary>
    /// Configuração da clínica e integrações. Financeiro.Configurar: alçada de aprovação, PIX e dados do recibo, plano de
    /// contas, feriados e o e-mail da clínica (a tela Integrações). Cobranca.ConfigurarRegua: ligar a régua que manda
    /// e-mail a paciente (envio a terceiro, decisão da direção pela LGPD).
    /// </summary>
    public static readonly IReadOnlySet<string> ConfiguracaoSensivel = new HashSet<string>(StringComparer.Ordinal)
    {
        PermissoesDoFinanceiro.Configurar,
        PermissoesDaCobranca.ConfigurarRegua,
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
        (Perfil.NomeFaturamento, PerfilDePartida.Faturamento),
        (Perfil.NomeRecepcao, PerfilDePartida.Recepcao),
        (Perfil.NomeProfissional, PerfilDePartida.Profissional),
        (Perfil.NomePainelDeChamada, PerfilDePartida.PainelDeChamada),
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
        ? "Tudo, e é o único que administra usuários, perfis e permissões, integrações e a configuração da clínica."
        : partida switch
        {
            PerfilDePartida.Gerente => "Toda a operação: financeiro, faturamento, recepção e análise. Não administra acessos nem integrações.",
            PerfilDePartida.Financeiro => "O financeiro e o faturamento: contas, caixa, conciliação, fechamento e guias.",
            PerfilDePartida.Faturamento => "O faturamento de convênios (guias, autorizações, lotes e glosas) e a leitura do financeiro, com recebimento e caixa.",
            PerfilDePartida.Recepcao => "Pacientes, agenda, a chegada do dia e o recebimento do particular no balcão. Só o valor da cobrança dela e os recebimentos que ela fez hoje: nenhum saldo nem relatório.",
            PerfilDePartida.Profissional => "A própria agenda do dia, só para ler. Nem recepção nem dinheiro.",
            PerfilDePartida.PainelDeChamada => "Só o painel de chamada da TV da sala de espera: primeiro nome, inicial e sala. Nada mais.",
            _ => "Perfil criado pela clínica: vê o que as permissões marcadas abaixo liberam.",
        };
}
