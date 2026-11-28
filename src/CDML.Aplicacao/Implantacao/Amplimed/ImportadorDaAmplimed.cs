using System.Globalization;
using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Implantacao;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Implantacao.Amplimed;

/// <summary>Quem age pela importação: pode tudo (como o Master) e assina "Importação Amplimed" em toda a trilha.</summary>
public sealed class UsuarioDaImportacao : IUsuarioAtual
{
    public static readonly Guid IdFixo = Guid.Parse("a3b11ed0-0000-4000-9000-00000000a3b1");

    public const string NomeFixo = "Importação Amplimed";

    public Guid? Id => IdFixo;

    public string Nome => NomeFixo;

    public bool Pode(string permissao) => true;
}

/// <summary>
/// A importação da base da Amplimed (dono, 23/11/2026): lê as tabelas do dump e grava no CDML pelos SERVIÇOS de sempre (cadastro
/// de paciente, de profissional, de convênio, de tipo de atendimento, marcação dos horários futuros) e, no que é histórico, pelas
/// fábricas do domínio (agendamento passado, atendimento finalizado, documento importado, alergia, anexo), para as regras valerem
/// e nada virar conta, guia, WhatsApp ou e-mail. Cada registro de lá ganha uma <see cref="OrigemImportada"/>: rodar de novo não
/// duplica. O relatório só leva ids de lá e motivos. Quem chama cuida da transação (o ensaio desfaz tudo no fim).
/// </summary>
public sealed class ImportadorDaAmplimed(
    IDadosDoFinanceiro dados,
    IRelogio relogio,
    IServicoDePacientes pacientes,
    IServicoDaAgenda agenda,
    IServicoDaMarcacao marcacao,
    IServicoDeCadastrosDoFaturamento faturamento,
    IServicoDeContrapartes contrapartes,
    IServicoDeConvenios convenios,
    IServicoDeCadastrosFinanceiros cadastros,
    IArmazenamentoDeArquivos arquivos)
{
    public const string PalavraDeConfirmacao = "AMPLIMED";
    public const string AcaoDaTrilha = "importacao.amplimed";
    public const int Lote = 200;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Autor Autor = new(UsuarioDaImportacao.IdFixo, UsuarioDaImportacao.NomeFixo);

    private readonly Dictionary<(string Tabela, string Id), Guid> _origens = [];
    private readonly Dictionary<string, Guid> _profissionais = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, string> _nomeDoProfissional = [];
    private readonly HashSet<string> _inativosDeLa = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Guid? Id, TipoDeAgendamento Natureza, int? Duracao)> _tipos = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Guid?> _convenios = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _nomeDoConvenio = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Guid> _pacientes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Guid Id, Guid Paciente, Guid Profissional, DateOnly Data, TimeOnly Inicio)> _atendidos = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Guid Atendimento, Guid Paciente, Guid Profissional, DateTimeOffset Em)> _consultas = new(StringComparer.Ordinal);
    private readonly HashSet<Guid> _agendamentosComAtendimento = [];
    private Func<Task>? _aposLote;
    private readonly List<(string Grupo, string Item)> _ordemDasQuebras = [];
    private readonly Dictionary<(string Grupo, string Item), int> _quebras = [];

    /// <summary>Soma 1 (ou n) numa quebra do relatório ("Agendamentos passados" › "Atendido").</summary>
    private void Q(string grupo, string item, int n = 1)
    {
        if (!_quebras.ContainsKey((grupo, item)))
        {
            _ordemDasQuebras.Add((grupo, item));
            _quebras[(grupo, item)] = 0;
        }

        _quebras[(grupo, item)] += n;
    }
    private int _pendentes;
    private RelatorioDaImportacao _r = new();

    /// <summary>Os pacientes do banco que NÃO vieram da importação (a recusa sem --forcar).</summary>
    public static async Task<int> PacientesForaDaImportacaoAsync(IDadosDoFinanceiro dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var importados = dados.Ler<OrigemImportada>().Where(o => o.Entidade == nameof(Paciente)).Select(o => o.IdNoCdml);
        return await dados.ContarAsync(dados.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente && !importados.Contains(c.Id)), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Importa tudo, na ordem das dependências. <paramref name="aposLote"/> é chamado a cada lote gravado (quem chama esquece o que
    /// o banco já guardou, para a memória não crescer). Nada é enviado para fora: quem chama monta o contêiner sem e-mail e sem WhatsApp.
    /// </summary>
    public async Task<RelatorioDaImportacao> ImportarAsync(IReadOnlyDictionary<string, TabelaDoDump> tabelas, string? pastaDeMidia, bool ensaio,
        Func<Task>? aposLote = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tabelas);
        _aposLote = aposLote;
        _r = new RelatorioDaImportacao { Ensaio = ensaio, Inicio = relogio.Agora };
        TabelaDoDump T(string nome) => tabelas.TryGetValue(nome, out var t) ? t : TabelaDoDump.Vazia(nome);

        dados.Adicionar(RegistroDeAuditoria.Novo(AcaoDaTrilha, "Importacao", null,
            $"Início da importação da Amplimed{(ensaio ? " (ENSAIO: será desfeita no fim)" : string.Empty)}", null, Autor, relogio.Agora));
        await dados.SalvarAsync(ct).ConfigureAwait(false);

        await CarregarOrigensAsync(ct).ConfigureAwait(false);
        await ProfissionaisAsync(T("usuarios"), ct).ConfigureAwait(false);
        await TiposAsync(T("procedimentos"), ct).ConfigureAwait(false);
        await ConveniosAsync(T("convenios"), ct).ConfigureAwait(false);
        await PacientesAsync(T("pacientes"), T("cidade"), T("estado"), ct).ConfigureAwait(false);
        await AlergiasAsync(T("pacientes"), T("allergies_patients"), T("allergies"), ct).ConfigureAwait(false);
        await AgendaAsync(T("eventos"), T("consulta"), T("cancel_reasons"), ct).ConfigureAwait(false);
        await ConsultasAsync(T("consulta"), T("consulta_cid10"), T("cid10_subcategorias"), ct).ConfigureAwait(false);
        await DocumentosAsync(T("documentosprescricoes"), T("documentos"), ct).ConfigureAwait(false);
        await ExamesAsync(T("pedidos_exames"), T("pedidos_exames_resultados"), T("exames_personalizados"), T("tiss_autorizacoes_proc"), ct).ConfigureAwait(false);
        await AnexosAsync(T("pacsdoc"), pastaDeMidia, ct).ConfigureAwait(false);
        await FotosAsync(T("pacientes"), pastaDeMidia, ct).ConfigureAwait(false);
        await ImagensAsync(T("pacsimg"), pastaDeMidia, ct).ConfigureAwait(false);
        await DesativarInativosAsync(ct).ConfigureAwait(false);
        await QuebraDosProfissionaisAsync(ct).ConfigureAwait(false);
        Fora(tabelas, T);
        foreach (var chave in _ordemDasQuebras.OrderBy(k => k.Grupo, StringComparer.Ordinal))
        {
            _r.Quebras.Add((chave.Grupo, chave.Item, _quebras[chave]));
        }

        _r.Fim = relogio.Agora;
        dados.Adicionar(RegistroDeAuditoria.Novo(AcaoDaTrilha, "Importacao", null, "Fim da importação da Amplimed: " + Cortar(_r.Resumo(), 900),
            ensaio ? "Ensaio: desfeita no fim" : null, Autor, relogio.Agora));
        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
        return _r;
    }

    // ───────────────────────── apoio ─────────────────────────

    private async Task CarregarOrigensAsync(CancellationToken ct)
    {
        var lista = await dados.ListarAsync(dados.Ler<OrigemImportada>().Where(o => o.Sistema == RegrasDaAmplimed.Sistema)
            .Select(o => new { o.Tabela, o.IdDeOrigem, o.IdNoCdml }), ct).ConfigureAwait(false);
        foreach (var o in lista)
        {
            _origens[(o.Tabela, o.IdDeOrigem)] = o.IdNoCdml;
        }
    }

    private bool JaImportado(string tabela, string id, out Guid idNoCdml) => _origens.TryGetValue((tabela, id), out idNoCdml);

    private void Origem(string tabela, string id, string entidade, Guid idNoCdml)
    {
        dados.Adicionar(OrigemImportada.Registrar(RegrasDaAmplimed.Sistema, tabela, id, entidade, idNoCdml, relogio.Agora));
        _origens[(tabela, id)] = idNoCdml;
        _pendentes++;
    }

    /// <summary>
    /// Grava o que está pendente ANTES de chamar um serviço: o serviço que recusa descarta tudo o que não foi gravado (e levaria junto o
    /// lote do histórico e as origens).
    /// </summary>
    private Task GravarPendentesAsync(CancellationToken ct) => _pendentes > 0 ? SalvarLoteAsync(true, ct) : Task.CompletedTask;

    /// <summary>Grava o que está pendente (no fim do lote, ou já) e esquece o que o banco já guardou (a memória não cresce).</summary>
    private async Task SalvarLoteAsync(bool agora, CancellationToken ct)
    {
        if (!agora && _pendentes < Lote)
        {
            return;
        }

        await dados.SalvarAsync(ct).ConfigureAwait(false);
        _pendentes = 0;
        dados.Descartar();
        if (_aposLote is not null)
        {
            await _aposLote().ConfigureAwait(false);
        }
    }

    private static string Cortar(string s, int max) => s.Length > max ? s[..max] : s;

    private static string Motivo(Resultado r, params string?[] sensiveis)
    {
        var frase = r.Erros.Count > 0 ? string.Join("; ", r.Erros.Select(e => $"{e.Campo}: {e.Frase}")) : r.Mensagem ?? "recusado pela regra";
        return RegrasDaAmplimed.Redigir(frase, sensiveis);
    }

    private static string Motivo(Exception e, params string?[] sensiveis) =>
        RegrasDaAmplimed.Redigir(e is RegrasVioladasException rv && rv.Erros.Count > 0 ? string.Join("; ", rv.Erros.Select(x => $"{x.Campo}: {x.Frase}")) : e.Message, sensiveis);

    private DateOnly Hoje => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(relogio.Agora, RegrasDaAmplimed.FusoDaClinica).DateTime);

    private DateTime AgoraNaClinica => TimeZoneInfo.ConvertTime(relogio.Agora, RegrasDaAmplimed.FusoDaClinica).DateTime;

    // ───────────────────────── 1. profissionais ─────────────────────────

    private async Task ProfissionaisAsync(TabelaDoDump usuarios, CancellationToken ct)
    {
        var c = _r.De(1, "Profissionais");
        var existentes = await dados.ListarAsync(dados.Ler<ProfissionalDaClinica>(), ct).ConfigureAwait(false);
        foreach (var p in existentes)
        {
            _nomeDoProfissional[p.Id] = p.Nome;
        }

        foreach (var u in usuarios.Linhas)
        {
            var codu = u.Texto("codu");
            if (codu is null)
            {
                continue;
            }

            var permissao = RegrasDaAmplimed.SemAcento(u.Texto("permissao") ?? string.Empty).ToUpperInvariant();
            if (permissao != "MEDICO")
            {
                _r.Ressalvar("usuarios", codu, $"fora: permissão \"{u.Texto("permissao") ?? "vazia"}\" não é profissional (as contas de acesso ficam com o dono em Acessos)");
                continue;
            }

            c.Lidos++;
            if (!RegrasDaAmplimed.Verdadeiro(u.Texto("usuarioAtivo")))
            {
                _inativosDeLa.Add(codu);
            }

            if (JaImportado("usuarios", codu, out var ja))
            {
                _profissionais[codu] = ja;
                c.JaImportados++;
                continue;
            }

            var nome = u.Texto("nome");
            var conselho = u.Texto("conselho")?.ToUpperInvariant();
            var numero = u.Texto("registroprof");
            var uf = u.Texto("registrouf")?.ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(nome))
            {
                _r.Recusar(c, "usuarios", codu, "sem nome");
                continue;
            }

            // Já cadastrado aqui com o mesmo registro: liga, não cria outro.
            var mesmo = existentes.FirstOrDefault(p => conselho is not null && numero is not null && p.Conselho == conselho && p.NumeroNoConselho == numero
                && p.UfDoConselho == (uf ?? string.Empty));
            if (mesmo is not null)
            {
                _profissionais[codu] = mesmo.Id;
                Origem("usuarios", codu, nameof(ProfissionalDaClinica), mesmo.Id);
                c.JaImportados++;
                _r.Ressalvar("usuarios", codu, "já estava cadastrado no CDML com o mesmo registro: ligado ao existente");
                continue;
            }

            var cbo = RegrasDaAmplimed.CboDoConselho(conselho);
            Guid id;
            if (conselho is not null && numero is not null && uf is not null && cbo is not null)
            {
                await GravarPendentesAsync(ct).ConfigureAwait(false);
                var r = await faturamento.CriarProfissionalAsync(new DadosDoProfissional(nome, conselho, numero, uf, cbo), ct).ConfigureAwait(false);
                if (!r.Sucesso)
                {
                    _r.Recusar(c, "usuarios", codu, Motivo(r, nome, numero));
                    continue;
                }

                id = r.Valor;
                if (u.Texto("especialidade") is not null)
                {
                    _r.Ressalvar("usuarios", codu, "a especialidade de lá é um código sem tabela no dump: escolha a especialidade em Cadastros");
                }
            }
            else
            {
                // Dono e Chefe (23/11/2026): entra desativado, com "A INFORMAR", para o histórico não se perder.
                var p = ProfissionalDaClinica.ImportarIncompleto(nome, conselho, uf, cbo, null, codu, relogio.Agora);
                dados.Adicionar(p);
                dados.Adicionar(RegistroDeAuditoria.Novo("profissional.importado", nameof(ProfissionalDaClinica), p.Id,
                    "Profissional importado da Amplimed sem conselho ou número: desativado até completar o cadastro", null, Autor, relogio.Agora));
                id = p.Id;
                _r.ProfissionaisACompletar.Add(codu);
            }

            _profissionais[codu] = id;
            _nomeDoProfissional[id] = nome.Length > 70 ? nome[..70] : nome;
            Origem("usuarios", codu, nameof(ProfissionalDaClinica), id);
            c.Importados++;
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
        foreach (var (codu, id) in _profissionais.Where(x => !_nomeDoProfissional.ContainsKey(x.Value)).ToList())
        {
            var nome = await dados.PrimeiroAsync(dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == id).Select(p => p.Nome), ct).ConfigureAwait(false);
            _nomeDoProfissional[id] = nome ?? "Profissional";
        }
    }

    // ───────────────────────── 2. tipos e convênios ─────────────────────────

    private async Task TiposAsync(TabelaDoDump procedimentos, CancellationToken ct)
    {
        var c = _r.De(2, "Tipos de atendimento");
        var existentes = await dados.ListarAsync(dados.Ler<TipoDeAtendimentoDaAgenda>().Select(t => new { t.Id, t.Nome, t.Natureza, t.DuracaoEmMinutos }), ct)
            .ConfigureAwait(false);
        foreach (var p in procedimentos.Linhas)
        {
            var cod = p.Texto("codproc");
            var nome = p.Texto("nome");
            if (cod is null)
            {
                continue;
            }

            c.Lidos++;
            var natureza = RegrasDaAmplimed.NaturezaDoProcedimento(nome);
            var minutos = p.Inteiro("tempoproc") is { } m && m >= AgendaDoProfissional.DuracaoMinima && m <= AgendaDoProfissional.DuracaoMaxima ? m : (int?)null;
            if (JaImportado("procedimentos", cod, out var ja))
            {
                var e = existentes.FirstOrDefault(x => x.Id == ja);
                _tipos[cod] = (ja, e?.Natureza ?? natureza, e?.DuracaoEmMinutos ?? minutos);
                c.JaImportados++;
                continue;
            }

            if (nome is null)
            {
                _r.Recusar(c, "procedimentos", cod, "sem nome");
                _tipos[cod] = (null, natureza, minutos);
                continue;
            }

            var mesmo = existentes.FirstOrDefault(x => string.Equals(RegrasDaAmplimed.ChaveDeTexto(x.Nome), RegrasDaAmplimed.ChaveDeTexto(nome), StringComparison.Ordinal));
            if (mesmo is not null)
            {
                _tipos[cod] = (mesmo.Id, mesmo.Natureza, mesmo.DuracaoEmMinutos);
                Origem("procedimentos", cod, nameof(TipoDeAtendimentoDaAgenda), mesmo.Id);
                c.JaImportados++;
                continue;
            }

            await GravarPendentesAsync(ct).ConfigureAwait(false);
            var r = await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento(nome, natureza, minutos, null, null, null), ct).ConfigureAwait(false);
            if (!r.Sucesso)
            {
                _r.Recusar(c, "procedimentos", cod, Motivo(r));
                _tipos[cod] = (null, natureza, minutos);
                continue;
            }

            if (!RegrasDaAmplimed.Verdadeiro(p.Texto("procAtivo")))
            {
                await marcacao.AtivarTipoAsync(r.Valor, false, ct).ConfigureAwait(false);
            }

            _tipos[cod] = (r.Valor, natureza, minutos);
            existentes.Add(new { Id = r.Valor, Nome = nome, Natureza = natureza, DuracaoEmMinutos = minutos ?? 30 });
            Origem("procedimentos", cod, nameof(TipoDeAtendimentoDaAgenda), r.Valor);
            c.Importados++;
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
        _r.DeFora.Add("Preços dos procedimentos e dos convênios: a tabela procedimentos não tem preço, os convênios vêm sem tabela (tabelaprocs = 0) e " +
            "valorUsuarios/valoresPPC não têm formato claro. Nenhum preço foi importado: cadastre a tabela do particular e as dos convênios no CDML.");
    }

    private async Task ConveniosAsync(TabelaDoDump tabela, CancellationToken ct)
    {
        var c = _r.De(3, "Convênios");
        Guid? receita = null;
        foreach (var l in tabela.Linhas)
        {
            var cod = l.Texto("codconvenio");
            var nome = l.Texto("nome");
            if (cod is null)
            {
                continue;
            }

            c.Lidos++;
            _nomeDoConvenio[cod] = nome ?? cod;
            if (RegrasDaAmplimed.EhParticular(nome))
            {
                _convenios[cod] = null;
                _r.Ressalvar("convenios", cod, "\"Particular\" não é convênio no CDML: quem tinha este convênio entra como particular");
                continue;
            }

            if (JaImportado("convenios", cod, out var ja))
            {
                _convenios[cod] = ja;
                c.JaImportados++;
                continue;
            }

            if (nome is null)
            {
                _r.Recusar(c, "convenios", cod, "sem nome");
                _convenios[cod] = null;
                continue;
            }

            receita ??= await ReceitaAsync(ct).ConfigureAwait(false);
            if (receita is null)
            {
                _r.Recusar(c, "convenios", cod, "o plano de contas não tem categoria de receita ativa: crie o plano de contas antes");
                _convenios[cod] = null;
                continue;
            }

            await GravarPendentesAsync(ct).ConfigureAwait(false);
            var contraparte = await contrapartes.CriarAsync(new DadosDaContraparte(TipoDeContraparte.Convenio, nome, null, null, null, null, null,
                "Importado da Amplimed", null), ct).ConfigureAwait(false);
            if (!contraparte.Sucesso)
            {
                _r.Recusar(c, "convenios", cod, Motivo(contraparte));
                _convenios[cod] = null;
                continue;
            }

            var ans = RegrasDaAmplimed.Digitos(l.Texto("registroans"));
            var r = await convenios.CriarAsync(new DadosDoConvenioDeFaturamento(contraparte.Valor, ans.Length == 6 ? ans : "000000", receita.Value), ct).ConfigureAwait(false);
            if (!r.Sucesso)
            {
                _r.Recusar(c, "convenios", cod, Motivo(r));
                _convenios[cod] = null;
                continue;
            }

            if (ans.Trim('0').Length == 0)
            {
                _r.Ressalvar("convenios", cod, "registro ANS vazio ou 000000 lá: confira no cadastro do convênio antes de faturar");
            }

            _convenios[cod] = r.Valor;
            Origem("convenios", cod, nameof(ConvenioDeFaturamento), r.Valor);
            c.Importados++;
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
    }

    private async Task<Guid?> ReceitaAsync(CancellationToken ct)
    {
        var plano = await cadastros.ListarPlanoDeContasAsync(false, ct).ConfigureAwait(false);
        return plano.Where(p => p.Natureza == NaturezaDaCategoria.Receita && p.AceitaLancamento && p.Ativa)
            .OrderBy(p => p.Codigo == "1.01" ? 0 : 1).ThenBy(p => p.Codigo, StringComparer.Ordinal).Select(p => (Guid?)p.Id).FirstOrDefault();
    }

    private Guid? Convenio(string? cod) => cod is not null && _convenios.TryGetValue(cod, out var id) ? id : null;

    // ───────────────────────── 3. pacientes ─────────────────────────

    private async Task PacientesAsync(TabelaDoDump tabela, TabelaDoDump cidades, TabelaDoDump estados, CancellationToken ct)
    {
        var c = _r.De(4, "Pacientes");
        var uf = estados.Linhas.Where(e => e.Texto("id") is not null).GroupBy(e => e.Texto("id")!).ToDictionary(g => g.Key, g => g.First().Texto("uf"), StringComparer.Ordinal);
        var cidade = cidades.Linhas.Where(x => x.Texto("id") is not null).GroupBy(x => x.Texto("id")!)
            .ToDictionary(g => g.Key, g => (Nome: g.First().Texto("nome"), Uf: g.First().Texto("estado") is { } e && uf.TryGetValue(e, out var u) ? u : null), StringComparer.Ordinal);
        var porCpf = new Dictionary<string, (Guid Id, string Codp)>(StringComparer.Ordinal);

        foreach (var l in tabela.Linhas)
        {
            var codp = l.Texto("codp");
            if (codp is null)
            {
                continue;
            }

            c.Lidos++;
            if (JaImportado("pacientes", codp, out var ja))
            {
                _pacientes[codp] = ja;
                c.JaImportados++;
                continue;
            }

            var nome = l.Texto("nome");
            var cpf = RegrasDaAmplimed.Cpf(l.Texto("cpf"), out var cpfInvalido);
            var email = l.Texto("email");
            var celular = l.Texto("celular");
            string?[] sensiveis = [nome, l.Texto("nome_registro"), l.Texto("cpf"), cpf, email, celular, l.Texto("rg"), l.Texto("nresp"), l.Texto("nmae")];
            if (string.IsNullOrWhiteSpace(nome))
            {
                _r.Recusar(c, "pacientes", codp, "sem nome");
                continue;
            }

            if (cpfInvalido)
            {
                _r.Ressalvar("pacientes", codp, "CPF inválido lá: entrou sem CPF");
            }

            // CPF repetido lá: a mesma pessoa, junta no primeiro (dono, 23/11/2026).
            if (cpf is not null && porCpf.TryGetValue(cpf, out var primeiro))
            {
                _pacientes[codp] = primeiro.Id;
                Origem("pacientes", codp, nameof(Paciente), primeiro.Id);
                c.JaImportados++;
                _r.Ressalvar("pacientes", codp, $"CPF repetido lá: juntado ao paciente de codp {primeiro.Codp}");
                continue;
            }

            if (cpf is not null && await dados.PrimeiroAsync(dados.Ler<Contraparte>().Where(x => x.Tipo == TipoDeContraparte.Paciente && x.Documento == cpf)
                    .Select(x => (Guid?)x.Id), ct).ConfigureAwait(false) is { } doBanco)
            {
                _pacientes[codp] = doBanco;
                porCpf[cpf] = (doBanco, codp);
                Origem("pacientes", codp, nameof(Paciente), doBanco);
                c.JaImportados++;
                _r.Ressalvar("pacientes", codp, "já havia paciente com este CPF no CDML: ligado ao existente (a ficha de lá não foi copiada por cima)");
                continue;
            }

            var dadosDoPaciente = Ficha(l, nome!, cpf, cidade, codp);
            await GravarPendentesAsync(ct).ConfigureAwait(false);
            var r = await pacientes.CadastrarAsync(dadosDoPaciente, ct).ConfigureAwait(false);
            if (!r.Sucesso)
            {
                // O que a ficha recusou (telefone, e-mail, endereço, nascimento...) sai, e tenta de novo: o paciente entra e o campo vai para o relatório.
                var campos = r.Erros.Select(e => e.Campo).Append(r.Campo).Where(x => !string.IsNullOrEmpty(x)).Select(x => x!.ToUpperInvariant()).ToHashSet();
                var semOsCampos = dadosDoPaciente with
                {
                    Telefone = campos.Contains("TELEFONE") ? null : dadosDoPaciente.Telefone,
                    TelefoneSecundario = campos.Contains("TELEFONESECUNDARIO") ? null : dadosDoPaciente.TelefoneSecundario,
                    Email = campos.Contains("EMAIL") ? null : dadosDoPaciente.Email,
                    Endereco = campos.Contains("ENDERECO") ? null : dadosDoPaciente.Endereco,
                    DataDeNascimento = campos.Contains("DATADENASCIMENTO") ? null : dadosDoPaciente.DataDeNascimento,
                    Cpf = campos.Contains("CPF") ? null : dadosDoPaciente.Cpf,
                    NomeSocial = campos.Contains("NOMESOCIAL") ? null : dadosDoPaciente.NomeSocial,
                    ResponsavelCpf = campos.Contains("RESPONSAVELCPF") ? null : dadosDoPaciente.ResponsavelCpf,
                    ObservacaoAdministrativa = campos.Contains("OBSERVACAOADMINISTRATIVA") ? null : dadosDoPaciente.ObservacaoAdministrativa,
                };
                var motivo = Motivo(r, sensiveis);
                r = semOsCampos == dadosDoPaciente ? r : await pacientes.CadastrarAsync(semOsCampos, ct).ConfigureAwait(false);
                if (!r.Sucesso)
                {
                    _r.Recusar(c, "pacientes", codp, Motivo(r, sensiveis));
                    continue;
                }

                _r.Ressalvar("pacientes", codp, "entrou sem o que a ficha recusou: " + motivo);
            }

            _pacientes[codp] = r.Valor;
            if (cpf is not null)
            {
                porCpf[cpf] = (r.Valor, codp);
            }

            Origem("pacientes", codp, nameof(Paciente), r.Valor);
            c.Importados++;
            if (l.Texto("nome_registro") is { } registro && !string.Equals(registro, nome, StringComparison.OrdinalIgnoreCase))
            {
                _r.Ressalvar("pacientes", codp, "nome de registro diferente do nome lá: guardado na observação da ficha");
            }

            // Convênio principal: com número de carteirinha, vira carteirinha; sem número (o comum lá), fica na observação.
            if (Convenio(l.Texto("convenio")) is { } convenioId && RegrasDaAmplimed.TemNumero(l.Texto("ncart")))
            {
                await GravarPendentesAsync(ct).ConfigureAwait(false);
                var cart = await pacientes.IncluirCarteirinhaAsync(r.Valor, convenioId, l.Texto("ncart"), RegrasDaAmplimed.Data(l.Texto("valicart")), ct).ConfigureAwait(false);
                if (!cart.Sucesso)
                {
                    _r.Ressalvar("pacientes", codp, "carteirinha recusada: " + Motivo(cart, sensiveis));
                }
            }

            await SalvarLoteAsync(false, ct).ConfigureAwait(false);
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
    }

    private DadosDoPaciente Ficha(LinhaDoDump l, string nome, string? cpf, Dictionary<string, (string? Nome, string? Uf)> cidades, string codp)
    {
        var nascimento = RegrasDaAmplimed.Data(l.Texto("dtnasc"));
        var (cidade, uf) = l.Texto("idcidade") is { } idc && cidades.TryGetValue(idc, out var cc) ? cc : (null, null);
        var endereco = RegrasDaAmplimed.Endereco(l.Texto("endereco"), l.Texto("numero"), l.Texto("comple"), l.Texto("bairro"), cidade, uf, l.Texto("cep"));
        var observacoes = new List<string>();
        if (l.Texto("nome_registro") is { } registro && !string.Equals(registro, nome, StringComparison.OrdinalIgnoreCase))
        {
            observacoes.Add($"Nome de registro na Amplimed: {registro}");
        }

        if (l.Texto("rg") is { } rg)
        {
            observacoes.Add($"RG: {rg}{(l.Texto("orgemissor") is { } o ? " " + o : string.Empty)}");
        }

        var convenio = l.Texto("convenio");
        if (Convenio(convenio) is not null && !RegrasDaAmplimed.TemNumero(l.Texto("ncart")) && convenio is not null && _nomeDoConvenio.TryGetValue(convenio, out var nomeDoConvenio))
        {
            observacoes.Add($"Convênio na Amplimed: {nomeDoConvenio} (sem número de carteirinha)");
        }

        if (RegrasDaAmplimed.Verdadeiro(l.Texto("inativo")))
        {
            observacoes.Add("Inativo na Amplimed");
        }

        if (l.Texto("obito")?.ToUpperInvariant() == "S")
        {
            observacoes.Add($"Óbito registrado na Amplimed{(RegrasDaAmplimed.Data(l.Texto("dataObito")) is { } d ? " em " + d.ToString("dd/MM/yyyy", Inv) : string.Empty)}");
        }

        observacoes.Add($"Importado da Amplimed (codp {codp})");
        var obs = string.Join(" · ", observacoes);
        var menor = Paciente.MenorDeIdade(nascimento, Hoje);
        var responsavel = l.Texto("nresp") ?? l.Texto("nmae");
        var parentesco = l.Texto("nresp") is null && l.Texto("nmae") is not null ? "Mãe" : null;
        if (menor && responsavel is null)
        {
            // A ficha pede o responsável do menor; lá não veio. Marca que falta, sem inventar.
            responsavel = "Não informado na Amplimed";
        }

        return new DadosDoPaciente(nome.Trim(), null, nascimento, cpf, RegrasDaAmplimed.Sexo(l.Texto("genero")),
            RegrasDaAmplimed.Telefone(l.Texto("ddi"), l.Texto("celular")), RegrasDaAmplimed.Telefone(l.Texto("ddi"), l.Texto("telf")), l.Texto("email"), endereco,
            false, false, false, null, menor ? responsavel : null, menor ? parentesco : null, null,
            menor ? RegrasDaAmplimed.Cpf(l.Texto("cpfresponsavel"), out _) : null, Cortar(obs, Paciente.ObservacaoMaxima), ConfirmarHomonimo: true);
    }

    private Guid? PacienteDe(string? codp) => codp is not null && _pacientes.TryGetValue(codp, out var id) ? id : null;

    private Guid? ProfissionalDe(string? codu) => codu is not null && _profissionais.TryGetValue(codu, out var id) ? id : null;

    // ───────────────────────── 4. alergias ─────────────────────────

    private async Task AlergiasAsync(TabelaDoDump tabelaDePacientes, TabelaDoDump doPaciente, TabelaDoDump catalogo, CancellationToken ct)
    {
        var c = _r.De(5, "Alergias");
        var nomes = catalogo.Linhas.Where(a => a.Texto("id") is not null).GroupBy(a => a.Texto("id")!).ToDictionary(g => g.Key, g => g.First().Texto("name"), StringComparer.Ordinal);
        var porPaciente = new Dictionary<string, List<(string Id, string Tabela, string Texto, GravidadeDaAlergia? Gravidade)>>(StringComparer.Ordinal);
        void Juntar(string codp, string tabela, string id, string? texto, GravidadeDaAlergia? g)
        {
            var t = TextoDoHtml.Limpar(texto);
            if (t is null)
            {
                return;
            }

            if (!porPaciente.TryGetValue(codp, out var lista))
            {
                porPaciente[codp] = lista = [];
            }

            foreach (var parte in t.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                lista.Add((id, tabela, Cortar(parte.TrimStart('•', ' '), ProblemaDoPaciente.DescricaoMaxima), g));
            }
        }

        foreach (var p in tabelaDePacientes.Linhas)
        {
            if (p.Texto("codp") is { } codp)
            {
                Juntar(codp, "pacientes.alergias", codp, p.Texto("alergias"), null);
            }
        }

        foreach (var a in doPaciente.Linhas.Where(a => a.Texto("deleted_at") is null))
        {
            if (a.Texto("codp") is not { } codp)
            {
                continue;
            }

            var nome = a.Texto("id_allergy") is { } idA && nomes.TryGetValue(idA, out var n) ? n : null;
            var descricao = TextoDoHtml.Limpar(a.Texto("description"));
            var texto = nome is null ? descricao : descricao is null ? nome : $"{nome} ({descricao})";
            var gravidade = a.Texto("severity")?.ToUpperInvariant() switch
            {
                "LEVE" => GravidadeDaAlergia.Leve,
                "MODERADA" => GravidadeDaAlergia.Moderada,
                "GRAVE" => GravidadeDaAlergia.Grave,
                _ => (GravidadeDaAlergia?)null,
            };
            Juntar(codp, "allergies_patients", a.Texto("id") ?? codp, texto, gravidade);
        }

        foreach (var (codp, itens) in porPaciente)
        {
            if (PacienteDe(codp) is not { } paciente)
            {
                foreach (var i in itens)
                {
                    c.Lidos++;
                    _r.Recusar(c, i.Tabela, i.Id, "o paciente não entrou");
                }

                continue;
            }

            var vistos = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (item, ordem) in itens.Select((x, k) => (x, k)))
            {
                c.Lidos++;
                var chave = RegrasDaAmplimed.ChaveDeTexto(item.Texto);
                var idDaOrigem = $"{codp}:{chave}";
                if (chave.Length == 0 || !vistos.Add(chave))
                {
                    continue; // repetida (o texto e a lista de lá falam a mesma coisa): uma só
                }

                if (JaImportado("alergias", idDaOrigem, out _))
                {
                    c.JaImportados++;
                    continue;
                }

                try
                {
                    var problema = ProblemaDoPaciente.Registrar(paciente, TipoDeProblema.Alergia, item.Texto, item.Gravidade, Autor, relogio.Agora);
                    dados.Adicionar(problema);
                    Origem("alergias", Cortar(idDaOrigem, OrigemImportada.IdDeOrigemMaximo), nameof(ProblemaDoPaciente), problema.Id);
                    c.Importados++;
                }
                catch (RegraVioladaException e)
                {
                    _r.Recusar(c, item.Tabela, item.Id, Motivo(e));
                }
            }

            await SalvarLoteAsync(false, ct).ConfigureAwait(false);
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
    }

    // ───────────────────────── 5. agenda ─────────────────────────

    private async Task AgendaAsync(TabelaDoDump eventos, TabelaDoDump consultas, TabelaDoDump motivos, CancellationToken ct)
    {
        var c = _r.De(6, "Agendamentos");
        var houveConsulta = consultas.Linhas.Select(x => (x.Texto("codp"), RegrasDaAmplimed.Data(x.Texto("dtconsulta"))))
            .Where(x => x.Item1 is not null && x.Item2 is not null).ToHashSet();
        var motivoDoCancelamento = motivos.Linhas.Where(m => m.Texto("id") is not null).GroupBy(m => m.Texto("id")!)
            .ToDictionary(g => g.Key, g => g.First().Texto("description"), StringComparer.Ordinal);
        var agora = AgoraNaClinica;
        var idsDeAntes = _origens.Where(o => o.Key.Tabela == "eventos").Select(o => o.Value).ToList();
        var atendidosDeAntes = idsDeAntes.Count == 0 ? [] : (await dados.ListarAsync(dados.Ler<Agendamento>()
            .Where(a => idsDeAntes.Contains(a.Id) && a.Situacao == SituacaoDoAgendamento.Atendido).Select(a => a.Id), ct).ConfigureAwait(false)).ToHashSet();

        foreach (var e in eventos.Linhas)
        {
            var id = e.Texto("id");
            if (id is null)
            {
                continue;
            }

            c.Lidos++;
            if (JaImportado("eventos", id, out var ja))
            {
                c.JaImportados++;
                if (atendidosDeAntes.Contains(ja))
                {
                    LembrarAtendido(id, ja, e);
                }

                continue;
            }

            var inicio = RegrasDaAmplimed.DataHora(e.Texto("start"));
            var paciente = PacienteDe(e.Texto("codp"));
            var profissional = ProfissionalDe(e.Texto("codu"));
            if (inicio is not { } ini)
            {
                _r.Recusar(c, "eventos", id, "sem data e hora de início");
                continue;
            }

            var passado = ini < agora;
            var destino = RegrasDaAmplimed.Destino(e.Texto("status"), passado, houveConsulta.Contains((e.Texto("codp"), DateOnly.FromDateTime(ini))));
            if (destino == DestinoDoEvento.Ignorar)
            {
                c.Lidos--;
                _r.Ressalvar("eventos", id, $"fora: situação \"{e.Texto("status") ?? "vazia"}\" (bloqueio de agenda ou sem situação)");
                continue;
            }

            if (paciente is null)
            {
                _r.Recusar(c, "eventos", id, e.Texto("codp") is null ? "sem paciente (codp vazio)" : "o paciente não entrou");
                continue;
            }

            if (profissional is null)
            {
                _r.Recusar(c, "eventos", id, "o profissional não entrou (não é \"Médico\" lá, ou foi recusado)");
                continue;
            }

            var fim = RegrasDaAmplimed.DataHora(e.Texto("end"));
            var (tipoId, natureza, duracaoDoTipo) = e.Texto("codproc") is { } cp && _tipos.TryGetValue(cp, out var t) ? t : (null, TipoDeAgendamento.Consulta, null);
            var duracao = fim is { } f && f > ini ? (int)(f - ini).TotalMinutes : duracaoDoTipo ?? 30;
            duracao = Math.Clamp(duracao, AgendaDoProfissional.DuracaoMinima, AgendaDoProfissional.DuracaoMaxima);
            if (TimeOnly.FromDateTime(ini).AddMinutes(duracao) <= TimeOnly.FromDateTime(ini))
            {
                duracao = Math.Max(AgendaDoProfissional.DuracaoMinima, (int)(TimeOnly.MaxValue - TimeOnly.FromDateTime(ini)).TotalMinutes);
            }

            var convenio = Convenio(e.Texto("codconvenio"));
            var obs = TextoDoHtml.Limpar(e.Texto("obsagen")) is { } o ? Cortar(o.Replace('\n', ' '), Agendamento.ObservacaoMaxima) : null;
            if (destino is DestinoDoEvento.Agendado or DestinoDoEvento.Confirmado)
            {
                await FuturoAsync(c, id, paciente.Value, profissional.Value, ini, duracao, natureza, tipoId, convenio, obs, destino, ct).ConfigureAwait(false);
                continue;
            }

            var situacao = destino switch
            {
                DestinoDoEvento.Atendido => SituacaoDoAgendamento.Atendido,
                DestinoDoEvento.Faltou => SituacaoDoAgendamento.Faltou,
                _ => SituacaoDoAgendamento.Cancelado,
            };
            var motivo = e.Texto("status") == "Reagendado"
                ? "Reagendado na Amplimed"
                : e.Texto("id_motivo") is { } im && motivoDoCancelamento.TryGetValue(im, out var dm) && dm is not null
                    ? $"Cancelado na Amplimed: {dm}"
                    : e.Texto("nome_motivo") is { } nm ? $"Cancelado na Amplimed: {nm}" : "Cancelado na Amplimed";
            try
            {
                var quando = RegrasDaAmplimed.Instante(fim is { } ff && ff > ini ? ff : ini);
                var a = Agendamento.DoHistorico(paciente.Value, profissional.Value, DateOnly.FromDateTime(ini), TimeOnly.FromDateTime(ini), duracao, natureza, convenio,
                    null, obs, situacao, motivo, Autor, quando, tipoId);
                dados.Adicionar(a);
                Origem("eventos", id, nameof(Agendamento), a.Id);
                Q(passado ? "Agendamentos passados" : "Agendamentos futuros", situacao switch
                {
                    SituacaoDoAgendamento.Atendido => "Atendido",
                    SituacaoDoAgendamento.Faltou => "Falta",
                    _ => "Cancelado",
                });
                LembrarAtendido(id, a.Id, e, a);
                c.Importados++;
            }
            catch (RegraVioladaException ex)
            {
                _r.Recusar(c, "eventos", id, Motivo(ex));
            }

            await SalvarLoteAsync(false, ct).ConfigureAwait(false);
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
    }

    private void LembrarAtendido(string eventoId, Guid agendamentoId, LinhaDoDump e, Agendamento? a = null)
    {
        if (a is not null && a.Situacao != SituacaoDoAgendamento.Atendido)
        {
            return;
        }

        if (PacienteDe(e.Texto("codp")) is { } p && ProfissionalDe(e.Texto("codu")) is { } prof && RegrasDaAmplimed.DataHora(e.Texto("start")) is { } ini)
        {
            _atendidos[eventoId] = (agendamentoId, p, prof, DateOnly.FromDateTime(ini), TimeOnly.FromDateTime(ini));
        }
    }

    /// <summary>
    /// O horário futuro entra pela marcação normal (a conta prevista do particular, "a receber no dia"); sem grade no CDML ou com
    /// conflito, entra como encaixe (e vai para as ressalvas). Nada de WhatsApp: a confirmação automática pede o consentimento, que a
    /// importação não traz.
    /// </summary>
    private async Task FuturoAsync(ContagemDaEntidade c, string id, Guid paciente, Guid profissional, DateTime ini, int duracao,
        TipoDeAgendamento natureza, Guid? tipoId, Guid? convenio, string? obs, DestinoDoEvento destino, CancellationToken ct)
    {
        await GravarPendentesAsync(ct).ConfigureAwait(false);
        var encaixe = false;
        var pedido = new DadosDoAgendamento(paciente, profissional, DateOnly.FromDateTime(ini), TimeOnly.FromDateTime(ini), natureza, convenio, false, duracao, null, obs, tipoId);
        var r = await agenda.MarcarAsync(pedido, ct).ConfigureAwait(false);
        if (!r.Sucesso && tipoId is not null && r.Campo == "tipo")
        {
            // O procedimento de lá está desativado (ou fora do sistema): o horário entra com a natureza, sem o tipo.
            pedido = pedido with { TipoDeAtendimentoId = null };
            r = await agenda.MarcarAsync(pedido, ct).ConfigureAwait(false);
            if (r.Sucesso)
            {
                _r.Ressalvar("eventos", id, "o tipo de atendimento está desativado: o horário futuro entrou sem o tipo, confira");
            }
        }

        if (!r.Sucesso && convenio is not null && r.Campo == "convenio")
        {
            r = await agenda.MarcarAsync(pedido with { ConvenioId = null }, ct).ConfigureAwait(false);
            if (r.Sucesso)
            {
                _r.Ressalvar("eventos", id, "o convênio recusou a marcação: entrou como particular, confira");
            }
        }

        if (!r.Sucesso && r.Campo is "inicio" or "profissional" && !(r.Mensagem ?? string.Empty).Contains("já passou", StringComparison.Ordinal))
        {
            var motivo = Motivo(r);
            r = await agenda.MarcarAsync(pedido with { Encaixe = true }, ct).ConfigureAwait(false);
            if (r.Sucesso)
            {
                encaixe = true;
                _r.Ressalvar("eventos", id, "futuro entrou como encaixe: " + motivo);
            }
        }

        if (!r.Sucesso)
        {
            _r.Recusar(c, "eventos", id, "horário futuro recusado pela agenda: " + Motivo(r));
            return;
        }

        var agendamento = r.Valor!.AgendamentoId;
        if (destino == DestinoDoEvento.Confirmado)
        {
            var conf = await agenda.ConfirmarAsync(agendamento, ct).ConfigureAwait(false);
            if (!conf.Sucesso)
            {
                _r.Ressalvar("eventos", id, "não deu para confirmar: " + Motivo(conf));
            }
        }

        Origem("eventos", id, nameof(Agendamento), agendamento);
        Q("Agendamentos futuros", destino == DestinoDoEvento.Confirmado ? "Confirmado" : "Agendado");
        if (encaixe)
        {
            Q("Agendamentos futuros", "Dos quais entraram como encaixe");
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
        c.Importados++;
    }

    // ───────────────────────── 6. consultas ─────────────────────────

    private async Task ConsultasAsync(TabelaDoDump consultas, TabelaDoDump consultaCid, TabelaDoDump subcategorias, CancellationToken ct)
    {
        var c = _r.De(7, "Atendimentos (consultas)");
        var cid = subcategorias.Linhas.Where(s => s.Texto("id_subcategoria") is not null).GroupBy(s => s.Texto("id_subcategoria")!)
            .ToDictionary(g => g.Key, g => (Codigo: CodigoDoCid(g.First().Texto("subcat")), Descricao: g.First().Texto("descricao")), StringComparer.Ordinal);
        var cidsDaConsulta = consultaCid.Linhas.Where(x => x.Texto("codcon") is not null).GroupBy(x => x.Texto("codcon")!)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Texto("id_subcategoria") is { } s && cid.TryGetValue(s, out var v) ? v : (null, null))
                .Where(v => v.Codigo is not null).Distinct().ToList(), StringComparer.Ordinal);
        var semCatalogo = consultaCid.Linhas.Count > 0 && subcategorias.Linhas.Count == 0;
        if (semCatalogo)
        {
            _r.DeFora.Add("consulta_cid10: a tabela cid10_subcategorias não veio, então os CIDs das consultas não puderam ser lidos. Traga o cid10_subcategorias.sql e rode de novo.");
        }

        // Os atendimentos das rodadas anteriores (para os documentos e exames acharem o atendimento).
        var jaFeitos = _origens.Where(o => o.Key.Tabela == "consulta").Select(o => o.Value).ToList();
        if (jaFeitos.Count > 0)
        {
            var lista = await dados.ListarAsync(dados.Ler<AtendimentoClinico>().Where(a => jaFeitos.Contains(a.Id))
                .Select(a => new { a.Id, a.PacienteId, a.ProfissionalId, a.FinalizadoEm, a.AgendamentoId }), ct).ConfigureAwait(false);
            var porId = lista.ToDictionary(a => a.Id);
            foreach (var o in _origens.Where(o => o.Key.Tabela == "consulta"))
            {
                if (porId.TryGetValue(o.Value, out var a))
                {
                    _consultas[o.Key.Id] = (a.Id, a.PacienteId, a.ProfissionalId, a.FinalizadoEm ?? relogio.Agora);
                    _agendamentosComAtendimento.Add(a.AgendamentoId);
                }
            }
        }

        foreach (var consulta in consultas.Linhas)
        {
            var codcon = consulta.Texto("codcon");
            if (codcon is null)
            {
                continue;
            }

            c.Lidos++;
            if (_consultas.ContainsKey(codcon))
            {
                c.JaImportados++;
                continue;
            }

            var data = RegrasDaAmplimed.Data(consulta.Texto("dtconsulta"));
            var paciente = PacienteDe(consulta.Texto("codp"));
            var profissional = ProfissionalDe(consulta.Texto("codu")) ?? ProfissionalDe(consulta.Texto("codu_finalizacao"));
            if (data is null)
            {
                _r.Recusar(c, "consulta", codcon, "sem data (dtconsulta)");
                continue;
            }

            if (paciente is null)
            {
                _r.Recusar(c, "consulta", codcon, "o paciente não entrou");
                continue;
            }

            // O agendamento atendido do mesmo paciente no dia (o do mesmo profissional primeiro); sem ele, um horário histórico só para a consulta.
            var candidatos = _atendidos.Values.Where(a => a.Paciente == paciente && a.Data == data && !_agendamentosComAtendimento.Contains(a.Id))
                .OrderBy(a => profissional is { } p && a.Profissional == p ? 0 : 1).ThenBy(a => a.Inicio).ToList();
            Agendamento? agendamento = null;
            Guid agendamentoId;
            TimeOnly hora;
            Guid profissionalDoAtendimento;
            if (candidatos.Count > 0)
            {
                agendamentoId = candidatos[0].Id;
                hora = candidatos[0].Inicio;
                profissionalDoAtendimento = profissional ?? candidatos[0].Profissional;
                if (profissionalDoAtendimento != candidatos[0].Profissional)
                {
                    profissionalDoAtendimento = candidatos[0].Profissional;
                    _r.Ressalvar("consulta", codcon, "o profissional da consulta é outro que o do horário do dia: ficou o do horário");
                }

                agendamento = await dados.PrimeiroAsync(dados.Ler<Agendamento>().Where(a => a.Id == agendamentoId), ct).ConfigureAwait(false);
            }
            else
            {
                if (profissional is null)
                {
                    _r.Recusar(c, "consulta", codcon, "o profissional não entrou e não há horário do dia na agenda");
                    continue;
                }

                hora = TimeOnly.MinValue;
                profissionalDoAtendimento = profissional.Value;
                try
                {
                    agendamento = Agendamento.DoHistorico(paciente.Value, profissional.Value, data.Value, hora, 30, TipoDeAgendamento.Consulta, null, null,
                        "Consulta da Amplimed sem horário na agenda de lá", SituacaoDoAgendamento.Atendido, null, Autor, RegrasDaAmplimed.Instante(data.Value.ToDateTime(hora)));
                    dados.Adicionar(agendamento);
                    Origem("consulta-agenda", codcon, nameof(Agendamento), agendamento.Id);
                    agendamentoId = agendamento.Id;
                }
                catch (RegraVioladaException ex)
                {
                    _r.Recusar(c, "consulta", codcon, Motivo(ex));
                    continue;
                }
            }

            if (agendamento is null)
            {
                _r.Recusar(c, "consulta", codcon, "o horário do dia não foi achado no banco");
                continue;
            }

            var cids = cidsDaConsulta.TryGetValue(codcon, out var lc) ? lc : [];
            var cidsEmTexto = new List<string>();
            foreach (var (codigo, descricao) in cids)
            {
                cidsEmTexto.Add(descricao is null ? codigo ?? string.Empty : $"{codigo} – {descricao}");
            }

            var (sinais, textoDosSinais) = RegrasDaAmplimed.Sinais(consulta.Texto("peso"), consulta.Texto("altura"), consulta.Texto("imc"), consulta.Texto("tempe"),
                consulta.Texto("pas"), consulta.Texto("pad"), consulta.Texto("freqres"), consulta.Texto("freqcar"));
            var evolucao = RegrasDaAmplimed.Evolucao(consulta["queixa"], consulta["anteceden"], consulta["antecedenfamilia"], consulta["descfis"], consulta["conduta"],
                consulta["plantrat"], textoDosSinais, cidsEmTexto)
                ?? "Atendimento registrado na Amplimed sem texto de evolução.";
            var partes = RegrasDaAmplimed.Dividir(evolucao, AtendimentoClinico.EvolucaoMaxima, AdendoDaEvolucao.TextoMaximo);
            var em = RegrasDaAmplimed.Instante(data.Value.ToDateTime(hora));
            var nome = _nomeDoProfissional.GetValueOrDefault(profissionalDoAtendimento, "Profissional");
            try
            {
                var at = AtendimentoClinico.Importar(agendamento, partes[0], sinais, cids.Count > 0 ? cids[0].Codigo : null, em, nome, RegrasDaAmplimed.NomeDoSistema);
                dados.Adicionar(at);
                foreach (var parte in partes.Skip(1))
                {
                    dados.Adicionar(AdendoDaEvolucao.ContinuacaoImportada(at, parte));
                    Q("Atendimentos", "Adendos de continuação (evolução longa)");
                }

                if (partes.Count > 1)
                {
                    _r.Ressalvar("consulta", codcon, $"evolução longa: a continuação entrou em {partes.Count - 1} adendo(s) com a data de lá");
                }

                if (RegrasDaAmplimed.Verdadeiro(consulta.Texto("arquivado")))
                {
                    _r.Ressalvar("consulta", codcon, "estava arquivada lá: entrou como as outras");
                }

                Origem("consulta", codcon, nameof(AtendimentoClinico), at.Id);
                Q("Atendimentos", candidatos.Count > 0 ? "Ligados ao horário atendido do dia" : "Com horário histórico criado só para a consulta");
                _agendamentosComAtendimento.Add(agendamentoId);
                _consultas[codcon] = (at.Id, at.PacienteId, at.ProfissionalId, em);
                c.Importados++;
            }
            catch (RegraVioladaException ex)
            {
                _r.Recusar(c, "consulta", codcon, Motivo(ex));
            }

            await SalvarLoteAsync(false, ct).ConfigureAwait(false);
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
    }

    /// <summary>"J069" → "J06.9"; "J06" fica. Nulo quando não tem cara de CID.</summary>
    public static string? CodigoDoCid(string? subcat)
    {
        try
        {
            return RegrasDoConsultorio.Cid(subcat);
        }
        catch (RegraVioladaException)
        {
            return null;
        }
    }

    // ───────────────────────── 7. documentos e exames ─────────────────────────

    private async Task DocumentosAsync(TabelaDoDump documentos, TabelaDoDump modelos, CancellationToken ct)
    {
        var c = _r.De(8, "Receitas e documentos");
        var nomeDoModelo = modelos.Linhas.Where(m => m.Texto("codd") is not null).GroupBy(m => m.Texto("codd")!)
            .ToDictionary(g => g.Key, g => g.First().Texto("nome"), StringComparer.Ordinal);
        foreach (var d in documentos.Linhas)
        {
            var id = d.Texto("id");
            if (id is null)
            {
                continue;
            }

            c.Lidos++;
            if (JaImportado("documentosprescricoes", id, out _))
            {
                c.JaImportados++;
                continue;
            }

            if (d.Texto("codcon") is not { } codcon || !_consultas.TryGetValue(codcon, out var consulta))
            {
                _r.Recusar(c, "documentosprescricoes", id, "a consulta dele não entrou (ou não existe)");
                continue;
            }

            var receita = d.Texto("docpresc") == RegrasDaAmplimed.DocprescDaReceita;
            var tipo = receita ? TipoDeDocumentoImportado.Receita : TipoDeDocumentoImportado.Documento;
            var titulo = receita ? "Receita" : d.Texto("codd") is { } codd && nomeDoModelo.TryGetValue(codd, out var nm) && nm is not null ? nm : "Documento";
            var texto = TextoDoHtml.Limpar(d["conteudo"]);
            if (texto is null)
            {
                _r.Recusar(c, "documentosprescricoes", id, "veio vazio");
                continue;
            }

            var em = RegrasDaAmplimed.DataHora(d.Texto("data_created")) is { } dc ? RegrasDaAmplimed.Instante(dc) : consulta.Em;
            var doc = DocumentoImportado.Registrar(consulta.Paciente, consulta.Atendimento, consulta.Profissional, tipo, em, titulo, texto,
                _nomeDoProfissional.GetValueOrDefault(consulta.Profissional), RegrasDaAmplimed.NomeDoSistema, relogio.Agora);
            dados.Adicionar(doc);
            Origem("documentosprescricoes", id, nameof(DocumentoImportado), doc.Id);
            Q("Documentos importados", receita ? "Receitas" : "Documentos");
            c.Importados++;
            await SalvarLoteAsync(false, ct).ConfigureAwait(false);
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
    }

    private async Task ExamesAsync(TabelaDoDump pedidos, TabelaDoDump resultados, TabelaDoDump personalizados, TabelaDoDump itensDaTiss, CancellationToken ct)
    {
        var c = _r.De(9, "Pedidos de exame (com resultados)");
        // Os exames de cada pedido (Chefe, 23/11/2026, com o dado real): tiss_autorizacoes_proc pelo id_pedido. id_pedido 0 ou vazio é
        // autorização de guia sem pedido: fica fora. O item apagado lá (deleted) também.
        var itens = itensDaTiss.Linhas.Where(i => i.Inteiro("id_pedido") is > 0 && i.Texto("deleted") is null)
            .GroupBy(i => i.Texto("id_pedido")!).ToDictionary(g => g.Key, g => g.OrderBy(i => i.Inteiro("id") ?? 0).ToList(), StringComparer.Ordinal);
        var semPedido = itensDaTiss.Linhas.Count(i => i.Inteiro("id_pedido") is null or <= 0);
        if (semPedido > 0)
        {
            _r.DeFora.Add($"tiss_autorizacoes_proc: {semPedido} linha(s) com id_pedido 0 ou vazio (autorização de guia sem pedido) não entram.");
        }

        var nomeDoExame = personalizados.Linhas.Where(p => p.Texto("codpro") is not null).GroupBy(p => p.Texto("codpro")!)
            .ToDictionary(g => g.Key, g => g.First().Texto("descpro"), StringComparer.Ordinal);
        var doPedido = resultados.Linhas.Where(r => r.Texto("data_delecao") is null && r.Texto("id_pedido") is not null).GroupBy(r => r.Texto("id_pedido")!)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        foreach (var p in pedidos.Linhas)
        {
            var id = p.Texto("id_pedido");
            if (id is null)
            {
                continue;
            }

            if (p.Texto("data_delecao") is not null || (p.Inteiro("codu_delecao") ?? 0) > 0)
            {
                _r.Ressalvar("pedidos_exames", id, "fora: apagado lá");
                continue;
            }

            c.Lidos++;
            if (JaImportado("pedidos_exames", id, out _))
            {
                c.JaImportados++;
                continue;
            }

            if (PacienteDe(p.Texto("codp")) is not { } paciente)
            {
                _r.Recusar(c, "pedidos_exames", id, "o paciente não entrou");
                continue;
            }

            (Guid Atendimento, Guid Paciente, Guid Profissional, DateTimeOffset Em)? consulta = p.Texto("codcon") is { } cc && _consultas.TryGetValue(cc, out var x) ? x : null;
            var profissional = ProfissionalDe(p.Texto("codu_criacao")) ?? consulta?.Profissional;
            var (texto, exames) = TextoDoPedido(itens.GetValueOrDefault(id) ?? [], doPedido.GetValueOrDefault(id) ?? [], nomeDoExame,
                p["indicacoes_clinicas"], p["observacao_pedido"]);
            if (exames == 0)
            {
                _r.Recusar(c, "pedidos_exames", id, "sem exame (nenhum item em tiss_autorizacoes_proc e nenhum resultado)");
                continue;
            }

            var em = RegrasDaAmplimed.DataHora(p.Texto("data_criacao")) is { } dc ? RegrasDaAmplimed.Instante(dc) : consulta?.Em ?? relogio.Agora;
            var doc = DocumentoImportado.Registrar(paciente, consulta?.Atendimento, profissional, TipoDeDocumentoImportado.PedidoDeExame, em,
                exames == 1 ? "Pedido de exame (1 exame)" : $"Pedido de exames ({exames})", texto,
                profissional is { } pr ? _nomeDoProfissional.GetValueOrDefault(pr) : null, RegrasDaAmplimed.NomeDoSistema, relogio.Agora);
            dados.Adicionar(doc);
            Origem("pedidos_exames", id, nameof(DocumentoImportado), doc.Id);
            c.Importados++;
            Q("Documentos importados", "Pedidos de exame");
            await SalvarLoteAsync(false, ct).ConfigureAwait(false);
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// O texto do pedido histórico: cada exame (descpro, o código TUSS e a quantidade) com o resultado do mesmo código, quando há;
    /// os resultados sem item no fim; a indicação clínica do pedido ou, vazia, a do primeiro item que tem; e a observação. Devolve
    /// também quantos exames o pedido tem (zero: o pedido é recusado).
    /// </summary>
    public static (string Texto, int Exames) TextoDoPedido(IReadOnlyList<LinhaDoDump> itens, IReadOnlyList<LinhaDoDump> resultados,
        IReadOnlyDictionary<string, string?> nomeDoExame, string? indicacaoDoPedido, string? observacao)
    {
        ArgumentNullException.ThrowIfNull(itens);
        ArgumentNullException.ThrowIfNull(resultados);
        ArgumentNullException.ThrowIfNull(nomeDoExame);
        var ptBr = CultureInfo.GetCultureInfo("pt-BR");
        string Resultado(LinhaDoDump r)
        {
            var valor = r.Texto("resultado_numerico") is { } num && decimal.TryParse(num, NumberStyles.Number, Inv, out var v) ? v.ToString("0.##", ptBr) : null;
            var texto = TextoDoHtml.Limpar(r["resultado_texto"])?.Replace("\n", " ", StringComparison.Ordinal);
            var quando = RegrasDaAmplimed.Data(r.Texto("data_resultado")) is { } dr ? $" ({dr.ToString("dd/MM/yyyy", Inv)})" : string.Empty;
            var juntos = string.Join(" · ", new[] { valor, texto }.Where(x => x is not null));
            return juntos.Length == 0 && quando.Length == 0 ? string.Empty : $"{juntos}{quando}".Trim();
        }

        var usados = new HashSet<LinhaDoDump>();
        var linhas = new List<string>();
        foreach (var i in itens)
        {
            var codigo = i.Texto("codpro");
            var nome = TextoDoHtml.Limpar(i["descpro"])?.Replace("\n", " ", StringComparison.Ordinal)
                ?? (codigo is not null && nomeDoExame.TryGetValue(codigo, out var n) && n is not null ? n : "Exame");
            var detalhes = new List<string>();
            if (codigo is not null) detalhes.Add($"TUSS {codigo}");
            if (i.Inteiro("quantia_sol") is > 1 and var q) detalhes.Add($"{q}x");
            var linha = $"• {nome}{(detalhes.Count > 0 ? $" ({string.Join(", ", detalhes)})" : string.Empty)}";
            var doItem = resultados.Where(r => !usados.Contains(r) && codigo is not null && string.Equals(r.Texto("codpro"), codigo, StringComparison.Ordinal)).ToList();
            foreach (var r in doItem)
            {
                usados.Add(r);
                if (Resultado(r) is { Length: > 0 } res) linha += $" — resultado: {res}";
            }

            linhas.Add(linha);
        }

        foreach (var r in resultados.Where(r => !usados.Contains(r)))
        {
            var codigo = r.Texto("codpro");
            var nome = codigo is not null && nomeDoExame.TryGetValue(codigo, out var n) && n is not null ? n : codigo is null ? "Exame" : $"Exame TUSS {codigo}";
            linhas.Add($"• {nome}{(Resultado(r) is { Length: > 0 } res ? $" — resultado: {res}" : string.Empty)}");
        }

        var partes = new List<string>();
        if (linhas.Count > 0)
        {
            partes.Add("Exames" + (resultados.Count > 0 ? " e resultados" : string.Empty) + "\n" + string.Join('\n', linhas));
        }

        var indicacao = TextoDoHtml.Limpar(indicacaoDoPedido) ?? itens.Select(i => TextoDoHtml.Limpar(i["indicacao_clinica_individual"])).FirstOrDefault(x => x is not null);
        if (indicacao is not null)
        {
            partes.Add("Indicação clínica\n" + indicacao);
        }

        if (TextoDoHtml.Limpar(observacao) is { } ob)
        {
            partes.Add("Observação\n" + ob);
        }

        return (string.Join("\n\n", partes), linhas.Count);
    }

    // ───────────────────────── 8. arquivos ─────────────────────────

    private async Task AnexosAsync(TabelaDoDump pacsdoc, string? pasta, CancellationToken ct)
    {
        var c = _r.De(10, "Anexos (PDFs)");
        foreach (var d in pacsdoc.Linhas)
        {
            var id = d.Texto("coddoc");
            if (id is null)
            {
                continue;
            }

            if (RegrasDaAmplimed.Verdadeiro(d.Texto("deleted")))
            {
                _r.Ressalvar("pacsdoc", id, "fora: apagado lá");
                continue;
            }

            c.Lidos++;
            if (JaImportado("pacsdoc", id, out _))
            {
                c.JaImportados++;
                continue;
            }

            if (PacienteDe(d.Texto("codp")) is not { } paciente)
            {
                _r.Recusar(c, "pacsdoc", id, "o paciente não entrou");
                continue;
            }

            var arquivo = RegrasDaAmplimed.NomeDoArquivo(d.Texto("enddoc"));
            var descricao = d.Texto("legenda") ?? d.Texto("nomedoc") ?? "Documento da Amplimed";
            var data = RegrasDaAmplimed.Data(d.Texto("datacad"));
            var atendimento = d.Texto("codConsulta") is { } cc && cc != "0" && _consultas.TryGetValue(cc, out var x) ? x.Atendimento : (Guid?)null;
            var anexo = await AnexarAsync(c, "pacsdoc", id, paciente, atendimento, TipoDeAnexo.Documento, descricao, data,
                pasta is null || arquivo is null ? null : Path.Combine(pasta, "amplimedfilespron", arquivo), d.Texto("nomedoc") ?? arquivo, ct, d.Texto("codu")).ConfigureAwait(false);
            if (anexo is { } a)
            {
                Origem("pacsdoc", id, nameof(AnexoDoPaciente), a);
                c.Importados++;
                await SalvarLoteAsync(false, ct).ConfigureAwait(false);
            }
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
    }

    /// <summary>O tipo de conteúdo pela extensão. O BMP fica como veio (o visor mostra toda imagem; o navegador abre BMP).</summary>
    public static string TipoDeConteudo(string caminho) => Path.GetExtension(caminho).ToUpperInvariant() switch
    {
        ".PDF" => "application/pdf",
        ".PNG" => "image/png",
        ".JPG" or ".JPEG" => "image/jpeg",
        ".BMP" => "image/bmp",
        ".DCM" => "application/dicom",
        _ => "application/octet-stream",
    };

    /// <summary>
    /// As imagens do prontuário (pacsimg não apagado; Chefe, 23/11/2026): anexo de imagem do paciente, com o arquivo de
    /// &lt;midia&gt;/amplimedfotospron/&lt;nome de endimg&gt;, a data, a legenda e o profissional de lá. A miniatura de lá é ignorada (o
    /// visor do CDML mostra a imagem inteira). DICOM entra como anexo genérico ("Outro"), sem prévia. Sem vínculo com atendimento
    /// (codConsulta vem 0). Um arquivo por vez, em fluxo: o volume (centenas de MB) nunca vai inteiro para a memória.
    /// </summary>
    private async Task ImagensAsync(TabelaDoDump pacsimg, string? pasta, CancellationToken ct)
    {
        var c = _r.De(12, "Imagens do prontuário (anexo)");
        foreach (var i in pacsimg.Linhas)
        {
            var id = i.Texto("codimg");
            if (id is null)
            {
                continue;
            }

            if (RegrasDaAmplimed.Verdadeiro(i.Texto("deleted")))
            {
                continue; // apagada lá: fora (só contada no fim)
            }

            c.Lidos++;
            if (JaImportado("pacsimg", id, out _))
            {
                c.JaImportados++;
                continue;
            }

            if (PacienteDe(i.Texto("codp")) is not { } paciente)
            {
                _r.Recusar(c, "pacsimg", id, "o paciente não entrou");
                continue;
            }

            var arquivo = RegrasDaAmplimed.NomeDoArquivo(i.Texto("endimg"));
            var dicom = RegrasDaAmplimed.Verdadeiro(i.Texto("dicom"));
            var legenda = i.Texto("legenda");
            var descricao = legenda ?? (dicom ? "Imagem DICOM do prontuário (Amplimed)" : "Imagem do prontuário (Amplimed)");
            var atendimento = i.Texto("codConsulta") is { } cc && cc != "0" && _consultas.TryGetValue(cc, out var x) ? x.Atendimento : (Guid?)null;
            var anexo = await AnexarAsync(c, "pacsimg", id, paciente, atendimento, dicom ? TipoDeAnexo.Outro : TipoDeAnexo.Imagem, descricao,
                RegrasDaAmplimed.Data(i.Texto("datacad")), pasta is null || arquivo is null ? null : Path.Combine(pasta, "amplimedfotospron", arquivo), arquivo, ct,
                i.Texto("codu"), dicom ? "application/dicom" : null).ConfigureAwait(false);
            if (anexo is { } a)
            {
                Origem("pacsimg", id, nameof(AnexoDoPaciente), a);
                c.Importados++;
                if (dicom)
                {
                    _r.Ressalvar("pacsimg", id, "DICOM: entrou como anexo genérico, sem prévia (abre pelo Baixar)");
                }

                await SalvarLoteAsync(false, ct).ConfigureAwait(false);
            }
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
    }

    private async Task FotosAsync(TabelaDoDump tabela, string? pasta, CancellationToken ct)
    {
        var c = _r.De(11, "Fotos do cadastro (anexo)");
        foreach (var l in tabela.Linhas)
        {
            var codp = l.Texto("codp");
            var arquivo = RegrasDaAmplimed.NomeDoArquivo(l.Texto("fotopac"));
            if (codp is null || arquivo is null)
            {
                continue;
            }

            c.Lidos++;
            if (JaImportado("pacientes.fotopac", codp, out _))
            {
                c.JaImportados++;
                continue;
            }

            if (PacienteDe(codp) is not { } paciente)
            {
                _r.Recusar(c, "pacientes.fotopac", codp, "o paciente não entrou");
                continue;
            }

            // O CDML não guarda foto no cadastro: a foto vira anexo do paciente (imagem).
            var anexo = await AnexarAsync(c, "pacientes.fotopac", codp, paciente, null, TipoDeAnexo.Imagem, "Foto do cadastro (Amplimed)", null,
                pasta is null ? null : Path.Combine(pasta, "amplimedfotospac", arquivo), arquivo, ct).ConfigureAwait(false);
            if (anexo is { } a)
            {
                Origem("pacientes.fotopac", codp, nameof(AnexoDoPaciente), a);
                c.Importados++;
                await SalvarLoteAsync(false, ct).ConfigureAwait(false);
            }
        }

        await SalvarLoteAsync(true, ct).ConfigureAwait(false);
    }

    private async Task<Guid?> AnexarAsync(ContagemDaEntidade c, string tabela, string id, Guid paciente, Guid? atendimento, TipoDeAnexo tipo, string descricao,
        DateOnly? data, string? caminho, string? nomeOriginal, CancellationToken ct, string? codu = null, string? tipoForcado = null)
    {
        if (caminho is null || !File.Exists(caminho))
        {
            _r.Recusar(c, tabela, id, "o arquivo não veio no zip");
            return null;
        }

        var tamanho = new FileInfo(caminho).Length;
        var nome = nomeOriginal ?? Path.GetFileName(caminho);
        var tipoDeConteudo = tipoForcado ?? TipoDeConteudo(caminho);
        try
        {
            AnexoDoPaciente.ConferirAntes(tipo, data is { } d && d > Hoje ? Hoje : data, Hoje, tamanho);
            ArquivoGuardado guardado;
            await using (var conteudo = File.OpenRead(caminho))
            {
                guardado = await arquivos.GuardarAsync(conteudo, nome, tipoDeConteudo, ct).ConfigureAwait(false);
            }

            // Quem enviou lá (o profissional de codu), quando se sabe; senão, a importação.
            var autor = ProfissionalDe(codu) is { } prof && _nomeDoProfissional.TryGetValue(prof, out var nomeProf)
                ? new Autor(null, Cortar($"{nomeProf} (Amplimed)", 200)) : Autor;
            var anexo = AnexoDoPaciente.Registrar(paciente, atendimento, tipo, Cortar(descricao, AnexoDoPaciente.DescricaoMaxima), data is { } dd && dd > Hoje ? Hoje : data,
                guardado.Chave, nome, guardado.TipoDeConteudo, guardado.Tamanho, guardado.Sha256, Hoje, autor, relogio.Agora);
            dados.Adicionar(anexo);
            return anexo.Id;
        }
        catch (RegraVioladaException e)
        {
            _r.Recusar(c, tabela, id, Motivo(e));
            return null;
        }
    }

    // ───────────────────────── 9. fim ─────────────────────────

    /// <summary>
    /// Quem estava inativo lá fica desativado aqui, menos quem tem horário futuro (desativado não recebe marcação nova; o horário já
    /// marcado fica e o dono decide). O histórico de quem é desativado continua aparecendo.
    /// </summary>
    private async Task DesativarInativosAsync(CancellationToken ct)
    {
        await GravarPendentesAsync(ct).ConfigureAwait(false);
        var hoje = Hoje;
        foreach (var codu in _inativosDeLa)
        {
            if (ProfissionalDe(codu) is not { } id || _r.ProfissionaisACompletar.Contains(codu))
            {
                continue;
            }

            var ativo = await dados.PrimeiroAsync(dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == id).Select(p => (bool?)p.Ativo), ct).ConfigureAwait(false);
            if (ativo is not true)
            {
                continue;
            }

            if (await dados.ExisteAsync(dados.Ler<Agendamento>().Where(a => a.ProfissionalId == id && a.Data >= hoje
                    && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)), ct).ConfigureAwait(false))
            {
                _r.Ressalvar("usuarios", codu, "inativo lá, mas com horário futuro: ficou ATIVO aqui; desative em Cadastros quando quiser");
                continue;
            }

            var r = await faturamento.DefinirProfissionalAtivoAsync(id, false, ct).ConfigureAwait(false);
            if (r.Sucesso)
            {
                _r.Ressalvar("usuarios", codu, "inativo lá: entrou desativado (o histórico aparece normalmente)");
            }
        }
    }

    /// <summary>
    /// Os profissionais de lá, cada um uma vez só: "A INFORMAR" (cadastro incompleto, desativado) vem antes de "inativo lá", que vem
    /// antes de "ativo". O inativo lá que ficou ativo por ter horário futuro aparece à parte.
    /// </summary>
    private async Task QuebraDosProfissionaisAsync(CancellationToken ct)
    {
        var porCodu = _profissionais.ToList();
        var ids = porCodu.Select(p => p.Value).Distinct().ToList();
        var lidos = (await dados.ListarAsync(dados.Ler<ProfissionalDaClinica>().Where(p => ids.Contains(p.Id)), ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
        foreach (var id in ids)
        {
            if (!lidos.TryGetValue(id, out var p))
            {
                continue;
            }

            var inativoLa = porCodu.Any(x => x.Value == id && _inativosDeLa.Contains(x.Key));
            Q("Profissionais", p.Incompleto ? "\"A INFORMAR\" (cadastro incompleto, desativados)"
                : !p.Ativo ? (inativoLa ? "Inativos lá (desativados aqui)" : "Desativados")
                : inativoLa ? "Ativos (inativos lá, mantidos por horário futuro)" : "Ativos");
        }
    }

    private void Fora(IReadOnlyDictionary<string, TabelaDoDump> tabelas, Func<string, TabelaDoDump> t)
    {
        int N(string nome) => t(nome).Linhas.Count;
        _r.DeFora.Add($"eventos_excluidos ({N("eventos_excluidos")}): marcações apagadas lá; não entram (decisão do Chefe, 23/11/2026).");
        var apagadas = t("pacsimg").Linhas.Count(l => RegrasDaAmplimed.Verdadeiro(l.Texto("deleted")));
        _r.DeFora.Add($"pacsimg: {apagadas} imagem(ns) apagada(s) lá não entram; as miniaturas (thumbnail) de lá são ignoradas (o visor do CDML mostra a imagem inteira).");
        _r.DeFora.Add($"evolucoes ({N("evolucoes")}): só ligam horário a consulta (sem texto); o conteúdo entra pela consulta.");
        _r.DeFora.Add("consulta_configuracao: configuração do modelo de prontuário da Amplimed.");
        _r.DeFora.Add("Contas de acesso (usuarios): nenhuma foi criada; o dono cria em Acessos. O \"Atendente\" não vira profissional.");
        _r.DeFora.Add("Consentimento de WhatsApp, SMS e e-mail: não importado (lá não há registro do consentimento). Sem ele, nenhuma confirmação automática sai; a recepção registra na ficha.");
        _r.DeFora.Add("Grade de horários (escalas_agenda): não importada; os horários livres seguem o horário da clínica. Os horários futuros fora dele (ou por cima de outro) entraram como encaixe.");
        foreach (var nome in tabelas.Keys.Where(k => k.StartsWith("faturamento", StringComparison.Ordinal) || k is "fluxodecaixa" or "modopagamento" or "finconf")
                     .OrderBy(k => k, StringComparer.Ordinal))
        {
            _r.Financeiro.Add($"{nome}: {N(nome)} linha(s)");
        }

        if (_r.Financeiro.Count > 0)
        {
            _r.Financeiro.Add("Nada do financeiro de lá foi importado (pedido do dono): as entradas \"A RECEBER\" de lá não têm baixa e não viram conta aqui.");
        }
    }
}
