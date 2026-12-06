using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;

namespace CDML.Aplicacao.Implantacao;

/// <summary>O que entra na exportação completa e o que fica de fora (para a tela e para o LEIA-ME).</summary>
public sealed record TabelaExportada(string Arquivo, string Entidade, int Linhas, string? Falha);

public interface IServicoDaExportacaoCompleta
{
    /// <summary>
    /// Financeiro.Exportar. Todos os cadastros e lançamentos da clínica num ZIP de CSVs (um por tabela, todas as colunas simples),
    /// em formato aberto, para a clínica guardar ou levar para outro sistema. Não inclui senha, chave nem conteúdo de prontuário.
    /// </summary>
    Task<Resultado<ArquivoGerado>> GerarAsync(CancellationToken ct = default);
}

/// <summary>
/// "Dado da clínica é da clínica" (CLAUDE.md, CX 3): a exportação completa em formato aberto. As tabelas são as entidades do
/// domínio (achadas por reflexão: toda tabela nova entra sozinha), menos as do acesso (usuário, senha, sessão) e as do
/// prontuário (LGPD: o conteúdo clínico só sai pelo profissional, não por quem tem permissão financeira). Coluna com nome de
/// segredo (senha, hash, token, chave, segredo) sai vazia. CSV igual ao do pacote do contador: UTF-8 com BOM, ";" e vírgula
/// decimal, para o Excel em português abrir direto.
/// </summary>
public sealed partial class ServicoDaExportacaoCompleta(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDaExportacaoCompleta
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Toda data com hora sai no horário da clínica, com o fuso escrito (ex.: 19/11/2026 18:21:00 -03:00). O banco devolve
    /// em UTC; sem a conversão, a mesma planilha misturava +00:00 e -03:00 (G18).
    /// </summary>
    private static readonly TimeZoneInfo FusoDaClinica = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>Namespaces que não saem: acesso (credenciais) e prontuário (conteúdo clínico).</summary>
    public static readonly string[] Fora = ["CDML.Dominio.Acesso", "CDML.Dominio.Consultorio"];

    /// <summary>
    /// Entidades dentro de um namespace protegido que NÃO são prontuário e saem mesmo assim (CX 3). A teleconsulta do agendamento
    /// só diz se o horário é por vídeo, quando foi marcado e o aceite do paciente; sem dado clínico (docs/decisoes/teleconsulta.md).
    /// O nome da sala e o link externo saem vazios: dão entrada na sala (<see cref="Segredo(Type, string)"/>).
    /// </summary>
    public static readonly Type[] DentroMesmoProtegidas = [typeof(Dominio.Consultorio.Teleconsulta.TeleconsultaDoAgendamento)];

    private static readonly MethodInfo LerTabela = typeof(ServicoDaExportacaoCompleta).GetMethod(nameof(LerAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    /// <summary>As entidades exportadas: classes do domínio com Id (Guid ou número), fora dos namespaces protegidos.</summary>
    public static IReadOnlyList<Type> Entidades { get; } = typeof(Dominio.Financeiro.Titulo).Assembly.GetTypes()
        .Where(t => t is { IsClass: true, IsAbstract: false, IsPublic: true } && !t.IsGenericType && t.Namespace is { } ns
            && (!Fora.Any(f => ns.StartsWith(f, StringComparison.Ordinal)) || DentroMesmoProtegidas.Contains(t))
            && t.GetProperty("Id") is { } id && (id.PropertyType == typeof(Guid) || id.PropertyType == typeof(long) || id.PropertyType == typeof(int))
            && t.GetConstructors().Length == 0) // entidade: só fábricas estáticas, o EF usa o construtor privado
        .OrderBy(t => t.Namespace, StringComparer.Ordinal).ThenBy(t => t.Name, StringComparer.Ordinal)
        .ToList();

    public Task<Resultado<ArquivoGerado>> GerarAsync(CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Exportar, async () =>
        {
            var tabelas = new List<TabelaExportada>();
            using var memoria = new MemoryStream();
            using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            {
                // Uma tabela de cada vez, em sequência (nada de leituras em paralelo no mesmo DbContext). Tudo lido antes de
                // escrever: o andamento do recado vem antes do recado, e a máscara de saúde precisa saber quais recados são de saúde.
                var lidas = new Dictionary<Type, IReadOnlyList<object>>();
                foreach (var tipo in Entidades)
                {
                    try
                    {
                        lidas[tipo] = await ((Task<List<object>>)LerTabela.MakeGenericMethod(tipo).Invoke(this, [ct])!).ConfigureAwait(false);
                    }
                    catch (InvalidOperationException ex)
                    {
                        // Tipo do domínio que não é tabela no banco (valor calculado, registro auxiliar): fica no LEIA-ME.
                        tabelas.Add(new TabelaExportada(CaminhoDoCsv(tipo), tipo.Name, 0, ex.Message.Split('.')[0]));
                    }
                }

                var recadosDeSaude = DadoDeSaudeNaExportacao.RecadosDeSaude(lidas);
                foreach (var (tipo, linhas) in lidas)
                {
                    var arquivo = CaminhoDoCsv(tipo);
                    Escrever(zip, arquivo, Csv(tipo, linhas, (l, c, v) => DadoDeSaudeNaExportacao.Mascarar(l, c, v, recadosDeSaude)));
                    tabelas.Add(new TabelaExportada(arquivo, tipo.Name, linhas.Count, null));
                }

                tabelas.Sort((a, b) => string.CompareOrdinal(a.Arquivo, b.Arquivo));

                Escrever(zip, "LEIA-ME.txt", LeiaMe(tabelas));
            }

            Auditar("implantacao.exportacao", "Exportacao", null,
                $"Exportação completa gerada: {tabelas.Count(t => t.Falha is null)} tabelas, {tabelas.Sum(t => t.Linhas)} linhas (sem acesso e sem prontuário)");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new ArquivoGerado($"cdml-exportacao-{Hoje:yyyy-MM-dd}.zip", "application/zip", memoria.ToArray());
        }, ct);

    private async Task<List<object>> LerAsync<T>(CancellationToken ct)
        where T : class =>
        (await Dados.ListarAsync(Dados.Ler<T>(), ct).ConfigureAwait(false)).Cast<object>().ToList();

    /// <summary>As colunas simples (texto, número, data, Guid, enum, bool), na ordem da classe; segredo sai vazio.</summary>
    public static IReadOnlyList<PropertyInfo> Colunas(Type tipo) => tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && Simples(Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType))
        .ToList();

    public static bool Segredo(string coluna) => NomeDeSegredo().IsMatch(coluna) && !CodigoDaOperadora.Contains(coluna);

    /// <summary>A coluna, na tabela dela: a "senha" de autorização da operadora (TISS) é dado da clínica, não segredo de acesso.</summary>
    public static bool Segredo(Type tipo, string coluna)
    {
        ArgumentNullException.ThrowIfNull(tipo);
        if (tipo == typeof(Dominio.Consultorio.Teleconsulta.TeleconsultaDoAgendamento)
            && coluna is nameof(Dominio.Consultorio.Teleconsulta.TeleconsultaDoAgendamento.Sala) or nameof(Dominio.Consultorio.Teleconsulta.TeleconsultaDoAgendamento.LinkExterno))
        {
            return true;
        }

        // A chave do "A fazer" é o endereço estável da sugestão ("falta:{agendamento}"), não segredo: sai como está.
        if (tipo == typeof(Dominio.Recepcao.DecisaoSobreSugestao) && coluna == nameof(Dominio.Recepcao.DecisaoSobreSugestao.Chave)) return false;
        return Segredo(coluna) && !(tipo == typeof(Dominio.Recepcao.AutorizacaoDoAgendamento) && coluna == nameof(Dominio.Recepcao.AutorizacaoDoAgendamento.Senha));
    }

    // Teste do gestor (24/11): o código de autorização da guia e a validade dele saíam em branco, como se fossem senha de acesso.
    private static readonly HashSet<string> CodigoDaOperadora = new(StringComparer.Ordinal) { "SenhaDaAutorizacao", "ValidadeDaSenha" };

    public static string Csv(Type tipo, IEnumerable<object> linhas) => Csv(tipo, linhas, (_, _, v) => v);

    /// <summary>O CSV da tabela, com <paramref name="valorQueSai"/> decidindo o que sai de cada coluna (a máscara de saúde).</summary>
    public static string Csv(Type tipo, IEnumerable<object> linhas, Func<object, string, object?, object?> valorQueSai)
    {
        ArgumentNullException.ThrowIfNull(tipo);
        ArgumentNullException.ThrowIfNull(valorQueSai);
        ArgumentNullException.ThrowIfNull(linhas);
        var colunas = Colunas(tipo);
        var csv = new StringBuilder();
        csv.Append(string.Join(';', colunas.Select(c => Celula(c.Name)))).Append("\r\n");
        foreach (var l in linhas)
        {
            csv.Append(string.Join(';', colunas.Select(c => Segredo(tipo, c.Name) ? string.Empty : Celula(Valor(valorQueSai(l, c.Name, c.GetValue(l))))))).Append("\r\n");
        }

        return csv.ToString();
    }

    private static bool Simples(Type t) =>
        t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(Guid) || t == typeof(DateOnly) || t == typeof(TimeOnly)
        || t == typeof(DateTime) || t == typeof(DateTimeOffset);

    private static string? Valor(object? v) => v switch
    {
        null => null,
        decimal d => d.ToString("0.00", PtBr),
        double d => d.ToString(PtBr),
        DateOnly d => d.ToString("dd/MM/yyyy", PtBr),
        TimeOnly h => h.ToString("HH:mm", PtBr),
        DateTimeOffset o => NaClinica(o),
        DateTime d => NaClinica(d.Kind == DateTimeKind.Local ? new DateTimeOffset(d) : new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc))),
        bool b => b ? "sim" : "não",
        _ => Convert.ToString(v, PtBr),
    };

    public static string NaClinica(DateTimeOffset quando) =>
        TimeZoneInfo.ConvertTime(quando, FusoDaClinica).ToString("dd/MM/yyyy HH:mm:ss zzz", PtBr);

    private static string Celula(string? texto) => CelulaDoCsv.Escrever(texto);

    /// <summary>O caminho do CSV da tabela no ZIP: a pasta do módulo e o nome em minúsculas com hífen (ex.: financeiro/titulo.csv).</summary>
    public static string CaminhoDoCsv(Type tipo)
    {
        ArgumentNullException.ThrowIfNull(tipo);
        return $"{tipo.Namespace!.Split('.').Last().ToLowerInvariant()}/{Arquivo(tipo.Name)}.csv";
    }

    private static string Arquivo(string nome) => string.Concat(nome.Select((c, i) => i > 0 && char.IsUpper(c) ? "-" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));

    /// <summary>Uma entrada do ZIP em UTF-8 com BOM (o Excel em português abre direto).</summary>
    public static void Escrever(ZipArchive zip, string nome, string conteudo)
    {
        ArgumentNullException.ThrowIfNull(zip);
        var entrada = zip.CreateEntry(nome, CompressionLevel.Optimal);
        using var destino = entrada.Open();
        using var escritor = new StreamWriter(destino, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        escritor.Write(conteudo);
    }

    private string LeiaMe(IReadOnlyList<TabelaExportada> tabelas)
    {
        var t = new StringBuilder();
        t.Append(CultureInfo.InvariantCulture, $"Exportação completa da clínica · gerada em {TimeZoneInfo.ConvertTime(Agora, FusoDaClinica):dd/MM/yyyy HH:mm} por {Autor.Nome}.\r\n\r\n");
        t.Append("Um CSV por tabela (UTF-8, separador \";\", vírgula decimal, datas dd/mm/aaaa; data com hora no horário de Brasília,\r\n");
        t.Append("com o fuso escrito). Cada linha tem o Id; as colunas que\r\n");
        t.Append("terminam em Id ligam uma tabela à outra (ex.: PacienteId aponta para cadastros/contraparte.csv).\r\n\r\n");
        t.Append("Fora desta exportação, de propósito:\r\n");
        t.Append("- usuários, senhas e sessões (acesso);\r\n");
        t.Append("- o conteúdo do prontuário (evolução, prescrição, atestado, exames, anexos): é dado de saúde (LGPD) e sai pelo\r\n");
        t.Append("  profissional responsável, não por esta exportação;\r\n");
        t.Append("- toda coluna com nome de senha, hash, token, chave, carimbo ou segredo sai vazia (o hash do link do orçamento\r\n");
        t.Append("  no portal também); da teleconsulta saem o aceite e as datas, sem o nome da sala nem o link externo;\r\n");
        t.Append("- o recado marcado como assunto de saúde sai com o assunto trocado e sem o texto (nem o dos andamentos), e as ações\r\n");
        t.Append("  clínicas da trilha de auditoria (consultório, sala e a antiga triagem) saem sem o resumo e o motivo.\r\n");
        t.Append("Texto que começa com = + - @ ganha um apóstrofo na frente, para a planilha não o executar como fórmula.\r\n\r\n");
        foreach (var x in tabelas)
        {
            t.Append(CultureInfo.InvariantCulture, $"{x.Arquivo}: {(x.Falha is null ? $"{x.Linhas} linhas" : "não é tabela no banco")}\r\n");
        }

        return t.ToString();
    }

    [GeneratedRegex("senha|hash|token|chave|carimbo|segredo|secret|password", RegexOptions.IgnoreCase)]
    private static partial Regex NomeDeSegredo();
}
