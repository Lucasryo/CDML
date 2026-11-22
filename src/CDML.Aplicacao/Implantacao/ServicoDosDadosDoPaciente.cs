using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Implantacao;

public interface IServicoDosDadosDoPaciente
{
    /// <summary>
    /// Recepcao.TermoDeDados. "Dados deste paciente" (LGPD, art. 18, II e V): a cópia do que a clínica guarda sobre UM
    /// paciente (cadastro, agenda, financeiro, faturamento) num ZIP de CSVs, para entregar ao titular. O prontuário não entra:
    /// é entregue pelo profissional (CFM), não pela recepção. Nem o recado sobre saúde e a trilha clínica (<see cref="DadoDeSaudeNaExportacao"/>).
    /// </summary>
    Task<Resultado<ArquivoGerado>> GerarAsync(Guid pacienteId, CancellationToken ct = default);
}

/// <summary>
/// A exportação de um paciente só. Mesmas tabelas e mesmo CSV da exportação completa (<see cref="ServicoDaExportacaoCompleta"/>):
/// toda tabela nova do domínio entra sozinha; acesso e prontuário ficam de fora; coluna de segredo sai vazia. Entra a linha que
/// É o paciente (Id), a que aponta para ele (PacienteId, ContraparteId) e, um nível abaixo, a que aponta para uma dessas (ex.:
/// o recebimento do título dele), desde que não aponte para outro paciente.
/// </summary>
public sealed class ServicoDosDadosDoPaciente(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDosDadosDoPaciente
{
    /// <summary>As colunas que dizem de quem é a linha.</summary>
    public static readonly string[] ColunasDoPaciente = ["PacienteId", "ContraparteId"];

    private static readonly MethodInfo LerTabela = typeof(ServicoDosDadosDoPaciente).GetMethod(nameof(LerAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    public Task<Resultado<ArquivoGerado>> GerarAsync(Guid pacienteId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoTermoEDosDocumentos.TermoDeDados, async () =>
        {
            var pessoa = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente), ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Paciente não encontrado: recarregue a ficha.", "paciente");

            // Uma tabela de cada vez, em sequência (nada de leituras em paralelo no mesmo DbContext).
            var tabelas = new Dictionary<Type, IReadOnlyList<object>>();
            foreach (var tipo in ServicoDaExportacaoCompleta.Entidades)
            {
                try
                {
                    tabelas[tipo] = await ((Task<List<object>>)LerTabela.MakeGenericMethod(tipo).Invoke(this, [ct])!).ConfigureAwait(false);
                }
                catch (InvalidOperationException)
                {
                    // Tipo do domínio que não é tabela no banco: não tem linha do paciente.
                }
            }

            // Dado de saúde só no consultório: o recado sobre saúde e a trilha clínica ficam com quem lê o prontuário.
            var doPaciente = DadoDeSaudeNaExportacao.SemDadoDeSaude(Selecionar(pacienteId, tabelas));
            using var memoria = new MemoryStream();
            using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (tipo, linhas) in doPaciente)
                {
                    ServicoDaExportacaoCompleta.Escrever(zip, ServicoDaExportacaoCompleta.CaminhoDoCsv(tipo), ServicoDaExportacaoCompleta.Csv(tipo, linhas));
                }

                ServicoDaExportacaoCompleta.Escrever(zip, "LEIA-ME.txt", LeiaMe(pessoa.Nome, doPaciente));
            }

            Auditar("lgpd.dados-do-paciente", nameof(Contraparte), pacienteId,
                $"Cópia dos dados do paciente gerada (LGPD art. 18): {doPaciente.Count} tabelas, {doPaciente.Sum(t => t.Value.Count)} linhas, sem prontuário");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new ArquivoGerado($"dados-do-paciente-{Hoje:yyyy-MM-dd}.zip", "application/zip", memoria.ToArray());
        }, ct);

    private async Task<List<object>> LerAsync<T>(CancellationToken ct)
        where T : class =>
        (await Dados.ListarAsync(Dados.Ler<T>(), ct).ConfigureAwait(false)).Cast<object>().ToList();

    /// <summary>
    /// As linhas do paciente, por tabela (só as tabelas com alguma linha). Regra pura, testada sem banco: a linha é dele quando
    /// o Id é o dele ou uma coluna do paciente aponta para ele; a linha filha entra quando aponta (coluna "…Id") para uma linha
    /// dele e nenhuma coluna do paciente aponta para outra pessoa.
    /// </summary>
    public static IReadOnlyDictionary<Type, IReadOnlyList<object>> Selecionar(Guid pacienteId, IReadOnlyDictionary<Type, IReadOnlyList<object>> tabelas)
    {
        ArgumentNullException.ThrowIfNull(tabelas);
        var escolhidas = new Dictionary<Type, List<object>>();
        var ids = new HashSet<Guid> { pacienteId };

        // 1) A pessoa e o que aponta para ela.
        foreach (var (tipo, linhas) in tabelas)
        {
            var id = tipo.GetProperty("Id");
            var dono = ColunasDoPaciente.Select(c => tipo.GetProperty(c)).OfType<PropertyInfo>().Where(p => EhGuid(p.PropertyType)).ToList();
            foreach (var l in linhas)
            {
                if (Igual(id?.GetValue(l), pacienteId) || dono.Any(p => Igual(p.GetValue(l), pacienteId)))
                {
                    Pegar(escolhidas, tipo, l);
                    if (id?.GetValue(l) is Guid g) ids.Add(g);
                }
            }
        }

        // 2) Um nível abaixo: a linha que aponta para uma linha dele (recebimento do título, item da guia).
        var filhas = new List<(Type Tipo, object Linha)>();
        foreach (var (tipo, linhas) in tabelas)
        {
            var refs = tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.Name.EndsWith("Id", StringComparison.Ordinal) && p.Name != "Id" && EhGuid(p.PropertyType)).ToList();
            var dono = refs.Where(p => ColunasDoPaciente.Contains(p.Name)).ToList();
            foreach (var l in linhas)
            {
                if (escolhidas.TryGetValue(tipo, out var ja) && ja.Contains(l)) continue;
                if (dono.Any(p => p.GetValue(l) is Guid outro && outro != pacienteId)) continue;
                if (refs.Any(p => p.GetValue(l) is Guid g && ids.Contains(g))) filhas.Add((tipo, l));
            }
        }

        foreach (var (tipo, l) in filhas) Pegar(escolhidas, tipo, l);
        return escolhidas.OrderBy(x => x.Key.Namespace, StringComparer.Ordinal).ThenBy(x => x.Key.Name, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => (IReadOnlyList<object>)x.Value);
    }

    private static bool EhGuid(Type t) => (Nullable.GetUnderlyingType(t) ?? t) == typeof(Guid);

    private static bool Igual(object? valor, Guid id) => valor is Guid g && g == id;

    private static void Pegar(Dictionary<Type, List<object>> escolhidas, Type tipo, object linha)
    {
        if (!escolhidas.TryGetValue(tipo, out var lista)) escolhidas[tipo] = lista = [];
        lista.Add(linha);
    }

    private string LeiaMe(string nome, IReadOnlyDictionary<Type, IReadOnlyList<object>> tabelas)
    {
        var t = new StringBuilder();
        t.Append(CultureInfo.InvariantCulture, $"Dados de {nome} guardados pela clínica · gerado em {Agora:dd/MM/yyyy HH:mm} por {Autor.Nome}.\r\n");
        t.Append("Pedido do titular pela Lei Geral de Proteção de Dados (Lei 13.709/2018, art. 18: acesso e portabilidade).\r\n\r\n");
        t.Append("Um CSV por tabela (UTF-8, separador \";\", vírgula decimal, datas dd/mm/aaaa). Abre direto no Excel.\r\n");
        t.Append("Entram o cadastro, a agenda, as chegadas, o financeiro (cobranças, pagamentos, recibos) e as guias dos convênios.\r\n\r\n");
        t.Append("Fora deste arquivo, de propósito:\r\n");
        t.Append("- o prontuário (evolução, receitas, atestados, exames): a cópia é pedida ao profissional responsável, que a entrega\r\n");
        t.Append("  assinada (Código de Ética Médica, art. 88). No sistema, ele a gera na ficha do paciente, em \"Cópia do prontuário\";\r\n");
        t.Append("- os recados marcados como assunto de saúde e o registro das ações clínicas (consultório, sala e a antiga triagem): vão\r\n");
        t.Append("  com o prontuário, pelo profissional;\r\n");
        t.Append("- dados de outras pessoas e da clínica (usuários, senhas, chaves).\r\n\r\n");
        foreach (var (tipo, linhas) in tabelas)
        {
            t.Append(CultureInfo.InvariantCulture, $"{ServicoDaExportacaoCompleta.CaminhoDoCsv(tipo)}: {linhas.Count} linhas\r\n");
        }

        return t.ToString();
    }
}
