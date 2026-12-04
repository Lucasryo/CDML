using System.Globalization;
using System.Text;
using CDML.Dominio.Acesso;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Gestao;

/// <summary>
/// As regras da auditoria (dono, 25/11/2026): a área de cada ação (pelo começo do código, "agenda.marcado" é da agenda), o texto
/// sem conteúdo clínico, o "antes → depois" quando o registro traz a troca, o rótulo das leituras e dos eventos de acesso e o CSV.
/// </summary>
public static class RegrasDaAuditoria
{
    /// <summary>O começo do código da ação de cada área. Estorno vale em qualquer área (o código tem "estorn").</summary>
    public static IReadOnlyDictionary<AreaDaAuditoria, string[]> Prefixos { get; } = new Dictionary<AreaDaAuditoria, string[]>
    {
        [AreaDaAuditoria.Agenda] = ["agenda", "recepcao", "espera", "feriado", "sala", "carteirinha", "portal"],
        [AreaDaAuditoria.Financeiro] = ["titulo", "parcela", "movimento", "caixa", "conciliacao", "balcao", "particular", "recibo", "recorrencia", "repasse",
            "pacote", "preco", "categoria", "centro", "conta", "forma", "mes", "meta", "extrato", "nfse", "plano", "orcamento", "financeiro"],
        [AreaDaAuditoria.Faturamento] = ["guia", "lote", "autorizacao", "convenio"],
        [AreaDaAuditoria.Prontuario] = ["consultorio", "anexo", "lgpd", "documento"],
        [AreaDaAuditoria.Cadastros] = ["paciente", "contraparte", "profissional", "especialidade", "catalogo", "configuracao", "recurso", "implantacao", "estoque", "gestao"],
        [AreaDaAuditoria.Relacionamento] = ["crm", "retencao", "whatsapp", "chat"],
    };

    /// <summary>
    /// As ações cujo texto gravado pode dizer algo clínico (o nome do kit é o do diagnóstico; o exame e o adendo por região dizem a
    /// região e o estado; o resultado diz o exame; o procedimento diz o que se fez). Os registros antigos ficam como estão no banco. Na auditoria aparece só o que aconteceu, e a busca por texto não olha o texto delas.
    /// </summary>
    public static IReadOnlyDictionary<string, string> TextoNeutro { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["consultorio.kit-aplicado"] = "Kit aplicado como rascunho no atendimento",
        ["consultorio.regiao-adendo"] = "Adendo ao exame por região",
        ["consultorio.resultado-de-exame"] = "Resultado de exame lançado",
        ["consultorio.regiao-avaliada"] = "Exame por região registrado",
        ["consultorio.regiao-corrigida"] = "Exame por região corrigido",
        ["consultorio.procedimento"] = "Procedimento marcado no atendimento",
    };

    public static AreaDaAuditoria Area(FonteDaAuditoria fonte, string acao)
    {
        ArgumentNullException.ThrowIfNull(acao);
        if (fonte == FonteDaAuditoria.Acesso) return AreaDaAuditoria.Acesso;
        if (fonte == FonteDaAuditoria.LeituraDoProntuario) return AreaDaAuditoria.Prontuario;
        if (acao.Contains("estorn", StringComparison.Ordinal)) return AreaDaAuditoria.Estornos;
        var prefixo = acao.Split('.')[0];
        foreach (var (area, prefixos) in Prefixos)
        {
            if (prefixos.Contains(prefixo, StringComparer.Ordinal)) return area;
        }

        return AreaDaAuditoria.Outros;
    }

    public static string Rotulo(AreaDaAuditoria a) => a switch
    {
        AreaDaAuditoria.Agenda => "Agenda e recepção",
        AreaDaAuditoria.Financeiro => "Financeiro",
        AreaDaAuditoria.Faturamento => "Faturamento",
        AreaDaAuditoria.Estornos => "Estornos",
        AreaDaAuditoria.Prontuario => "Prontuário",
        AreaDaAuditoria.Acesso => "Acesso",
        AreaDaAuditoria.Cadastros => "Cadastros",
        AreaDaAuditoria.Relacionamento => "Relacionamento",
        _ => "Outros",
    };

    /// <summary>O texto da ação, sem o conteúdo clínico (ver <see cref="TextoNeutro"/>).</summary>
    public static string TextoSemDadoClinico(string acao, string resumo) => TextoNeutro.TryGetValue(acao, out var neutro) ? neutro : resumo;

    /// <summary>
    /// O "antes → depois" de um registro que traz a troca ("Dra. X em Recepção: ligado → desligado" dá "ligado" e "desligado").
    /// Sem a seta, nada.
    /// </summary>
    public static (string? Antes, string? Depois) AntesEDepois(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var seta = texto.IndexOf(" → ", StringComparison.Ordinal);
        if (seta < 0) return (null, null);
        var esquerda = texto[..seta];
        var dois = esquerda.LastIndexOf(": ", StringComparison.Ordinal);
        var antes = (dois >= 0 ? esquerda[(dois + 2)..] : esquerda).Trim();
        var direita = texto[(seta + 3)..];
        var fim = direita.IndexOfAny([';', '\n']);
        var depois = (fim >= 0 ? direita[..fim] : direita).Trim();
        return antes.Length == 0 || depois.Length == 0 ? (null, null) : (antes, depois);
    }

    public static string Leitura(OndeFoiLido onde) => onde switch
    {
        OndeFoiLido.Atendimento => "Abriu o atendimento",
        OndeFoiLido.Historico => "Abriu o histórico",
        OndeFoiLido.Documento => "Abriu um documento",
        OndeFoiLido.Anexo => "Abriu um anexo",
        OndeFoiLido.CopiaDoProntuario => "Gerou a cópia do prontuário",
        OndeFoiLido.Evolucoes => "Abriu as evoluções",
        OndeFoiLido.ImpressaoDeEvolucoes => "Imprimiu as evoluções",
        OndeFoiLido.EvolucaoCopiada => "Copiou a evolução anterior",
        OndeFoiLido.Triagem => "Abriu a triagem (registro antigo)",
        OndeFoiLido.PreConsulta => "Leu a pré-consulta do paciente",
        _ => "Abriu as alergias e problemas",
    };

    public static string Evento(TipoDeEventoDeAcesso t) => t switch
    {
        TipoDeEventoDeAcesso.SenhaRecusada => "Senha recusada",
        TipoDeEventoDeAcesso.ContaBloqueada => "Conta bloqueada por tentativas",
        TipoDeEventoDeAcesso.EntradaDeContaBloqueada => "Tentou entrar com a conta bloqueada",
        TipoDeEventoDeAcesso.CodigoRecusado => "Código de verificação recusado",
        TipoDeEventoDeAcesso.Entrou => "Entrou",
        TipoDeEventoDeAcesso.EntrouComCodigoDeRecuperacao => "Entrou com código de recuperação",
        TipoDeEventoDeAcesso.EntrouEmComputadorConfiavel => "Entrou (computador confiável)",
        TipoDeEventoDeAcesso.Saiu => "Saiu",
        TipoDeEventoDeAcesso.SaiuDeTodasAsSessoes => "Saiu de todas as sessões",
        TipoDeEventoDeAcesso.SenhaTrocada => "Trocou a senha",
        TipoDeEventoDeAcesso.SegundoFatorCadastrado => "Cadastrou o aplicativo autenticador",
        TipoDeEventoDeAcesso.SegundoFatorZerado => "Autenticador zerado",
        TipoDeEventoDeAcesso.UsuarioCriado => "Usuário criado",
        TipoDeEventoDeAcesso.AcessosAlterados => "Acessos alterados",
        TipoDeEventoDeAcesso.UsuarioDesativado => "Usuário desativado",
        TipoDeEventoDeAcesso.UsuarioReativado => "Usuário reativado",
        TipoDeEventoDeAcesso.Desbloqueado => "Conta desbloqueada",
        TipoDeEventoDeAcesso.CodigoDeRecuperacaoEmitido => "Códigos de recuperação emitidos",
        TipoDeEventoDeAcesso.RedefinicaoPedida => "Pediu para redefinir a senha",
        TipoDeEventoDeAcesso.SenhaRedefinida => "Redefiniu a senha",
        TipoDeEventoDeAcesso.SenhaProvisoriaDefinida => "Senha provisória definida",
        TipoDeEventoDeAcesso.PrimeiroGestorCriado => "Primeiro gestor criado",
        TipoDeEventoDeAcesso.PerfilAlterado => "Perfil alterado",
        TipoDeEventoDeAcesso.PermissoesNovasIncorporadas => "Permissões novas incorporadas",
        TipoDeEventoDeAcesso.EntradaDeContaInativa => "Tentou entrar com a conta desativada",
        _ => "Evento de acesso",
    };

    /// <summary>O CSV da exportação: ponto e vírgula (o Excel em português abre direto), com BOM, aspas quando precisa.</summary>
    public static string Csv(IEnumerable<LinhaDaAuditoria> linhas)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        var fuso = Fuso;
        var sb = new StringBuilder();
        sb.Append("Data;Hora;Quem;Área;Tipo;O quê;Paciente;Entidade;Motivo;Antes;Depois\r\n");
        foreach (var l in linhas)
        {
            var local = TimeZoneInfo.ConvertTime(l.Quando, fuso);
            string[] campos =
            [
                local.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), local.ToString("HH:mm:ss", CultureInfo.InvariantCulture), l.Quem, Rotulo(l.Area),
                Fonte(l.Fonte), l.Texto, l.Paciente ?? string.Empty, l.Entidade ?? string.Empty, l.Motivo ?? string.Empty, l.Antes ?? string.Empty, l.Depois ?? string.Empty,
            ];
            sb.Append(string.Join(';', campos.Select(Celula))).Append("\r\n");
        }

        return sb.ToString();
    }

    public static string Fonte(FonteDaAuditoria f) => f switch
    {
        FonteDaAuditoria.LeituraDoProntuario => "Leitura do prontuário",
        FonteDaAuditoria.Acesso => "Acesso",
        _ => "Ação",
    };

    private static TimeZoneInfo Fuso
    {
        get
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"); }
            catch (TimeZoneNotFoundException) { return TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "BRT", "BRT"); }
        }
    }

    /// <summary>A célula do CSV: aspas quando há separador, aspas ou quebra; e o "=" do começo neutralizado (injeção de fórmula).</summary>
    private static string Celula(string valor)
    {
        var v = valor.Length > 0 && "=+-@".Contains(valor[0], StringComparison.Ordinal) ? "'" + valor : valor;
        return v.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? "\"" + v.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : v;
    }
}
