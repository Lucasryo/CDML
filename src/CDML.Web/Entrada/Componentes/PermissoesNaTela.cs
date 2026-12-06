using CDML.Aplicacao.Acesso;

namespace CDML.Web.Entrada.Componentes;

/// <summary>Um setor do menu com as permissões que moram nele, na ordem do catálogo.</summary>
public sealed record SetorDasPermissoes(string Nome, IReadOnlyList<PermissaoDeclarada> Permissoes);

/// <summary>
/// v114 (dono, 05/12/2026: "não dá para saber o que cada caixinha libera"): a grade de permissões agrupa as áreas pelos setores do
/// menu (a pessoa procura onde ela trabalha) e cada marca mostra uma frase curta do que libera. A frase é a Descricao do
/// [Permissao]; para as que os módulos declararam sem ela, vale a daqui, escrita a partir do que o serviço confere. Só texto de
/// tela: quem decide o que cada permissão libera é o serviço.
/// </summary>
public static class PermissoesNaTela
{
    /// <summary>Os setores, na ordem do menu.</summary>
    public static readonly IReadOnlyList<string> Setores = ["Recepção", "Consultório", "Financeiro", "Convênios", "Gestão", "Configuração"];

    /// <summary>O setor do menu de cada módulo. Módulo novo sem linha aqui cai em Configuração (e o teste avisa).</summary>
    private static readonly Dictionary<string, string> SetorDoModulo = new(StringComparer.Ordinal)
    {
        ["Recepcao"] = "Recepção", ["Recados"] = "Recepção",
        ["Consultorio"] = "Consultório", ["SalaDeProcedimentos"] = "Consultório",
        ["Financeiro"] = "Financeiro", ["Cobranca"] = "Financeiro",
        ["Faturamento"] = "Convênios",
        ["Analise"] = "Gestão", ["Satisfacao"] = "Gestão", ["Gestao"] = "Gestão",
        ["Acessos"] = "Configuração", ["Cadastros"] = "Configuração", ["Integracoes"] = "Configuração", ["Particular"] = "Configuração", ["Treinamento"] = "Configuração",
    };

    /// <summary>A frase das permissões declaradas sem Descricao (Financeiro, Convênios e Cobrança), pelo código.</summary>
    private static readonly Dictionary<string, string> Frases = new(StringComparer.Ordinal)
    {
        ["Cobranca.ConfigurarRegua"] = "Ligar ou desligar a régua e mudar horário, limites, etapas e textos das mensagens.",
        ["Cobranca.RegistrarPromessa"] = "Pausar a cobrança (promessa, pedido, contestação) e marcar ou tirar o “não me contate”.",
        ["Cobranca.EnviarManual"] = "Enviar mensagem fora da régua, reenviar e-mail e concluir as tarefas da equipe.",
        ["Faturamento.Ver"] = "Consultar guias, lotes, convênios, glosas, prazos e indicadores, sem alterar.",
        ["Faturamento.Lancar"] = "Criar, editar, marcar pronta e cancelar guias, informar autorização e manter as carteirinhas.",
        ["Faturamento.Baixar"] = "Dar baixa com o número do portal, gerar e entregar lotes, registrar retorno, glosa e recurso.",
        ["Faturamento.Configurar"] = "Cadastrar convênios, preços, regras e profissionais, mudar a situação e juntar duplicados.",
        ["Faturamento.AprovarPerda"] = "Dar como perda a glosa de uma guia, com motivo.",
        ["Financeiro.Ver"] = "Ver painel, contas, extratos, caixa, relatórios e conferências, sem alterar.",
        ["Financeiro.Lancar"] = "Lançar e alterar contas, recorrências, anexos, notas importadas e estoque, e vender pacote.",
        ["Financeiro.Receber"] = "Registrar recebimento de conta a receber, emitir recibo e PIX e preparar a nota de serviço.",
        ["Financeiro.Pagar"] = "Registrar pagamento de conta a pagar, transferência entre contas e tarifa do banco.",
        ["Financeiro.Aprovar"] = "Aprovar ou recusar pagamento acima da alçada.",
        ["Financeiro.OperarCaixa"] = "Abrir, suprir, sangrar e fechar o próprio caixa e conferir o fechamento do balcão.",
        ["Financeiro.ReabrirCaixa"] = "Reabrir um caixa já fechado, de qualquer pessoa, com motivo.",
        ["Financeiro.FecharMes"] = "Fechar o mês: trava os lançamentos com data nele.",
        ["Financeiro.ReabrirMes"] = "Reabrir um mês fechado, com motivo.",
        ["Financeiro.Conciliar"] = "Importar o extrato do banco, casar, desfazer e ignorar linhas e lançar a partir delas.",
        ["Financeiro.Exportar"] = "Gerar o pacote do contador, a DMED e as exportações de notas e da clínica inteira.",
        ["Financeiro.ConfigurarRepasses"] = "Cadastrar e encerrar as regras de repasse dos profissionais.",
        ["Financeiro.FecharRepasses"] = "Fechar o repasse (gera a conta a pagar), estorná-lo e lançar ajustes.",
        ["Cadastros.Editar"] = "Criar, alterar e desativar fornecedores e clientes do financeiro.",
    };

    public static string Setor(PermissaoDeclarada p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return SetorDoModulo.GetValueOrDefault(p.Modulo, "Configuração");
    }

    /// <summary>Verdadeiro quando o módulo tem setor escolhido aqui (o teste cobra de módulo novo).</summary>
    public static bool TemSetor(string modulo) => SetorDoModulo.ContainsKey(modulo);

    /// <summary>
    /// A frase curta do que a permissão libera: a primeira frase da Descricao (o resto, as ressalvas, fica em <see cref="Detalhe"/>).
    /// Nula só para permissão nova sem Descricao (o teste cobra).
    /// </summary>
    public static string? Frase(PermissaoDeclarada p)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (string.IsNullOrWhiteSpace(p.Descricao)) return Frases.GetValueOrDefault(p.Codigo);
        var fim = FimDaPrimeiraFrase(p.Descricao);
        return fim < 0 ? p.Descricao : p.Descricao[..fim];
    }

    /// <summary>A Descricao inteira, quando a tela mostra só a primeira frase dela (vai na dica do ponteiro); nula quando já está toda à vista.</summary>
    public static string? Detalhe(PermissaoDeclarada p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return !string.IsNullOrWhiteSpace(p.Descricao) && FimDaPrimeiraFrase(p.Descricao) >= 0 ? p.Descricao : null;
    }

    /// <summary>Onde acaba a primeira frase (o ponto incluído) quando há outra depois dela; -1 quando a descrição é uma frase só.</summary>
    private static int FimDaPrimeiraFrase(string descricao)
    {
        for (var i = 0; i < descricao.Length - 2; i++)
        {
            if (descricao[i] == '.' && descricao[i + 1] == ' ' && char.IsUpper(descricao[i + 2])) return i + 1;
        }

        return -1;
    }

    /// <summary>O rótulo com a primeira letra maiúscula ("registrar chegada" → "Registrar chegada").</summary>
    public static string Rotulo(PermissaoDeclarada p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return p.Rotulo.Length == 0 ? p.Rotulo : char.ToUpper(p.Rotulo[0], System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + p.Rotulo[1..];
    }

    /// <summary>
    /// v114: a permissão que foi separada em outras (elas herdam dela) e ficou marcada "(antiga)" não libera mais nada; fica declarada
    /// só como origem da herança. A grade não a mostra: marca que não muda nada é marca enganosa.
    /// </summary>
    public static bool Aposentada(PermissaoDeclarada p, IEnumerable<PermissaoDeclarada> todas)
    {
        ArgumentNullException.ThrowIfNull(p);
        return p.Rotulo.EndsWith("(antiga)", StringComparison.Ordinal) && todas.Any(o => o.HerdaDe == p.Codigo);
    }

    /// <summary>As permissões por setor do menu (só os setores com alguma), cada um com as áreas juntas.</summary>
    public static IReadOnlyList<SetorDasPermissoes> PorSetor(IEnumerable<PermissaoDeclarada> todas)
    {
        var lista = todas as IReadOnlyCollection<PermissaoDeclarada> ?? todas.ToList();
        return lista.Where(p => !Aposentada(p, lista)).GroupBy(Setor).OrderBy(g => Setores.ToList().IndexOf(g.Key))
            .Select(g => new SetorDasPermissoes(g.Key, g.GroupBy(p => p.Area).SelectMany(a => a).ToList())).ToList();
    }
}
