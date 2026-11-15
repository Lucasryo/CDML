namespace CDML.Dominio.Acesso;

/// <summary>
/// Declara uma permissão. Cada módulo escreve as suas como constantes de texto numa classe sua,
/// marcadas com este atributo; o catálogo de acessos as acha sozinho (por reflexão, nos
/// assemblies CDML.*) e a tela do gestor as lista sem conhecer o módulo:
/// <code>
/// public static class PermissoesDoFinanceiro
/// {
///     [Permissao("Contas a pagar", "Pagar", PerfisDePartida = PerfilDePartida.Financeiro)]
///     public const string Pagar = "Financeiro.Pagar";
/// }
/// </code>
/// O código é "Modulo.Acao" (letras e algarismos, sem espaço) e não muda depois de publicado:
/// ele fica gravado nos perfis e nos usuários. O rótulo e a área podem mudar à vontade.
/// </summary>
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
public sealed class PermissaoAttribute(string area, string rotulo) : Attribute
{
    /// <summary>O grupo na tela de acessos (uma linha da tabela). Ex.: "Contas a pagar".</summary>
    public string Area { get; } = area;

    /// <summary>O verbo curto que aparece na caixa de marcar. Ex.: "pagar", "estornar".</summary>
    public string Rotulo { get; } = rotulo;

    /// <summary>Uma frase opcional que explica o que a permissão libera.</summary>
    public string? Descricao { get; init; }

    /// <summary>
    /// Os perfis de partida que já nascem com esta permissão. O Gestor tem todas, sempre; aqui se
    /// diz quais perfis de partida (Financeiro, Faturamento, Recepção, Profissional, Gerente) também a recebem. Permissão de módulo novo chega a esses
    /// perfis na primeira partida em que aparece; depois disso, quem decide é o gestor.
    /// </summary>
    public PerfilDePartida PerfisDePartida { get; init; }
}

/// <summary>Os perfis com que toda clínica começa. O gestor pode criar outros e mudar estes.</summary>
[Flags]
public enum PerfilDePartida
{
    Nenhum = 0,
    Financeiro = 1,
    Faturamento = 2,
    /// <summary>Recepção: pacientes, agenda e a chegada do dia. Não vê dinheiro (decisão do dono, 15/11/2026).</summary>
    Recepcao = 4,
    /// <summary>Profissional de saúde: a própria agenda. Não vê recepção nem dinheiro.</summary>
    Profissional = 8,
    /// <summary>
    /// Gerente: toda a operação (financeiro, faturamento, recepção, análise), sem administrar acessos. Não precisa ser
    /// declarado: o Gerente recebe sozinho toda permissão que a classificação das permissões (na aplicação) não marca
    /// como administração.
    /// </summary>
    Gerente = 16,
    /// <summary>
    /// Painel de chamada: a conta da TV da sala de espera. Só abre o painel (primeiro nome, inicial e sala); nem recepção,
    /// nem agenda, nem dinheiro (docs/decisoes/recepcao.md).
    /// </summary>
    PainelDeChamada = 32
}

/// <summary>Uma permissão que esta instalação já viu: a que aparecer pela primeira vez é dada aos perfis de partida que a declaram.</summary>
public sealed class PermissaoConhecida
{
    private PermissaoConhecida() { }

    public PermissaoConhecida(string codigo, DateTimeOffset vistaEm)
    {
        Codigo = codigo;
        VistaEm = vistaEm;
    }

    public string Codigo { get; private set; } = string.Empty;

    public DateTimeOffset VistaEm { get; private set; }
}
