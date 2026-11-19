using System.Text;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Telas;
using CDML.Web.Design;

namespace CDML.Web.Previa;

public sealed class FluxoDaPrevia(BancoDaPrevia b) : IFluxoDeCaixa
{
    public async Task<FluxoDoMes> FluxoAsync(int ano, int mes, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        var hoje = b.Hoje;
        var inicio = new DateOnly(ano, mes, 1);
        var fim = inicio.AddMonths(1).AddDays(-1);
        decimal[] ep = [18412.60m, 21890.35m, 16204.18m, 14713.90m, 7191.52m];
        decimal[] er = [19120.30m, 22787.00m, 0, 0, 0];
        decimal[] sp = [12617.25m, 13792.48m, 14886.10m, 7611.73m, 3205.91m];
        decimal[] sr = [12240.12m, 12743.00m, 0, 0, 0];
        var semanas = new List<SemanaDoFluxo>();
        decimal saldoP = 41280m, saldoR = 41280m;
        for (var k = 0; k < 5; k++)
        {
            var de = inicio.AddDays(k * 7);
            if (de > fim) break;
            var ate = de.AddDays(6) > fim ? fim : de.AddDays(6);
            var passou = de <= hoje;
            saldoP += ep[k] - sp[k];
            if (passou) saldoR += er[k] - sr[k];
            semanas.Add(new(de == ate ? Formato.Data(de)[..5] : $"{de.Day:00} a {ate:dd/MM}", ep[k], passou ? er[k] : null, sp[k], passou ? sr[k] : null, saldoP, passou ? saldoR : null));
        }
        return new(ano, mes, 41280m, saldoR, saldoP, ep.Sum(), er.Sum(), sp.Sum(), sr.Sum(), semanas);
    }

    public async Task<ResultadoDoMes> ResultadoAsync(int ano, int mes, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        static LinhaDoResultado L(string g, string c, decimal v, decimal a, bool total = false)
        {
            var variacao = a == 0 ? (decimal?)null : Math.Round((v - a) / Math.Abs(a) * 100, 1);
            var boa = variacao is null || (v >= 0 ? variacao >= 0 : variacao <= 0);
            return new(g, c, v, a, variacao, total, boa);
        }
        List<LinhaDoResultado> linhas =
        [
            L("Receita", "Particular", 38418.75m, 35907.20m), L("Receita", "Convênios", 61231.40m, 63482.65m), L("Receita", "Receita bruta", 99650.15m, 99389.85m, true),
            L("Receita", "Impostos sobre a receita", -6975.50m, -6957.30m), L("Receita", "Receita líquida", 92674.65m, 92432.55m, true),
            L("Despesas", "Pessoal", -28400m, -28400m), L("Despesas", "Repasses a profissionais", -24612.83m, -25127.44m), L("Despesas", "Aluguel e condomínio", -6200m, -6200m),
            L("Despesas", "Materiais", -4830.40m, -5212.90m), L("Despesas", "Taxas de cartão e de banco", -1512.30m, -1398.75m), L("Despesas", "Outras despesas", -3940.10m, -3105.60m),
            L("Despesas", "Total de despesas", -69495.63m, -69444.69m, true),
        ];
        const decimal resultado = 92674.65m - 69495.63m;
        const decimal anterior = 92432.55m - 69444.69m;
        var anteriorMes = new DateOnly(ano, mes, 1).AddMonths(-1);
        return new(ano, mes, b.MesesFechados.Contains((ano, mes)), Formato.Mes(anteriorMes.Year, anteriorMes.Month).Split(' ')[0], linhas, 92674.65m, 69495.63m, resultado, anterior,
            Math.Round((resultado - anterior) / anterior * 100, 1));
    }

    public async Task<PrevisaoDeCaixa> PrevisaoAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        const decimal saldo = 58204.18m;
        var serie = new List<decimal>();
        var s = saldo;
        for (var d = 1; d <= 90; d++)
        {
            s += (d % 7 == 3 ? 9800m : 1650m) - (d % 30 == 8 ? 21000m : 1100m) - (d == 38 ? 52000m : 0);
            serie.Add(Math.Round(s, 2));
        }
        HorizonteDaPrevisao H(int n)
        {
            var parte = serie.Take(n).ToList();
            var menor = parte.Min();
            var entradas = Enumerable.Range(1, n).Sum(d => d % 7 == 3 ? 9800m : 1650m);
            return new(n, entradas, entradas - (parte[^1] - saldo), parte[^1], menor, b.Hoje.AddDays(parte.IndexOf(menor) + 1));
        }
        var negativo = serie.FindIndex(v => v < 0);
        return new(saldo, [H(30), H(60), H(90)], serie, negativo < 0 ? null : b.Hoje.AddDays(negativo + 1));
    }
}

public sealed class FechamentoDaPrevia(BancoDaPrevia b) : IFechamentoDoMes
{
    public async Task<IReadOnlyList<MesNaTela>> MesesAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
            return Enumerable.Range(0, 12).Select(i => b.Hoje.AddMonths(-i)).Select(d =>
            {
                var fechado = b.MesesFechados.Contains((d.Year, d.Month));
                var em = new DateTimeOffset(d.Year, d.Month, 1, 18, 0, 0, TimeSpan.FromHours(-3)).AddMonths(1).AddDays(4);
                return new MesNaTela(d.Year, d.Month, fechado, fechado ? BancoDaPrevia.Usuaria : null, fechado ? (em > b.Agora ? b.Agora : em) : null);
            }).ToList();
    }

    private static readonly string[] Pacote =
    [
        "Extrato conciliado de cada conta (PDF e planilha)", "Contas recebidas e pagas no mês, com categoria e centro de custo (planilha)",
        "Resultado do mês por competência (PDF)", "Recibos emitidos (PDF)", "Fechamentos de caixa do mês (PDF)", "Arquivos de extrato importados, como vieram do banco",
    ];

    public async Task<FechamentoDoMes> LerAsync(int ano, int mes, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var semPar = b.Pares.Count(p => p.Estado != EstadoDoPar.Conciliado);
            var fechado = b.MesesFechados.Contains((ano, mes));
            List<ItemDoFechamento> itens =
            [
                new("Extrato do Banco Pioneiro conciliado", semPar == 0, semPar == 0 ? null : $"{semPar} linhas sem par", "conciliacao"),
                new("Caixa fechado em todos os dias com movimento", b.EstadoDoCaixa != EstadoDoCaixa.Aberto, b.EstadoDoCaixa == EstadoDoCaixa.Aberto ? "o caixa de hoje está aberto" : null, "caixa"),
                new("Contas pagas com categoria", true, null, null),
                new("Recebimentos com conta de destino", true, null, null),
                new("Contas aguardando aprovação resolvidas", !b.Contas.Any(c => c.Situacao == SituacaoDaConta.AguardandoAprovacao),
                    b.Contas.Any(c => c.Situacao == SituacaoDaConta.AguardandoAprovacao) ? "1 conta aguardando aprovação" : null, Enderecos.Pagar(SituacaoDaConta.AguardandoAprovacao)),
            ];
            // O mês anterior em aberto é aviso (não impede), como no motor (ServicoDeFechamentoDeMes.ConferirAsync), agora também na prévia (B18).
            var anterior = new DateOnly(ano, mes, 1).AddMonths(-1);
            if (!b.MesesFechados.Contains((anterior.Year, anterior.Month)))
                itens.Add(new($"{Formato.Mes(anterior.Year, anterior.Month)} ainda está aberto.", true, "aviso: não impede fechar", $"fechamento?mes={anterior:yyyy-MM}"));
            return new(ano, mes, fechado ? EstadoDoMes.Fechado : EstadoDoMes.Aberto, itens, fechado ? BancoDaPrevia.Usuaria : null, fechado ? b.Agora : null, Pacote);
        }
    }

    public async Task<ResultadoDaAcao> FecharAsync(int ano, int mes, CancellationToken ct = default)
    {
        var f = await LerAsync(ano, mes, ct);
        var faltam = f.Itens.Count(i => !i.Pronto);
        if (faltam > 0) return ResultadoDaAcao.Recusado($"O mês não foi fechado: {faltam} itens da lista ainda pedem conferência.");
        lock (b.Trava) b.MesesFechados.Add((ano, mes));
        return ResultadoDaAcao.Feito($"{Formato.Mes(ano, mes)} fechado. Lançamentos do mês só mudam reabrindo, com motivo.");
    }

    public async Task<ResultadoDaAcao> ReabrirAsync(int ano, int mes, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("O mês continua fechado.", new Dictionary<string, string> { ["Motivo"] = "Escreva por que o mês precisa ser reaberto." });
        lock (b.Trava) b.MesesFechados.Remove((ano, mes));
        return ResultadoDaAcao.Feito($"{Formato.Mes(ano, mes)} reaberto. O motivo ficou na trilha.");
    }

    public async Task<ArquivoGerado> PacoteDoContadorAsync(int ano, int mes, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        var texto = $"Pacote do contador (PRÉVIA, dados fictícios) · {Formato.Mes(ano, mes)}\n" + string.Join('\n', Pacote.Select(p => "- " + p));
        return new($"contador-{ano:0000}-{mes:00}-previa.txt", "text/plain", Encoding.UTF8.GetBytes(texto));
    }
}

public sealed class CadastrosDaPrevia(BancoDaPrevia b) : ICadastros
{
    public async Task<IReadOnlyList<ContaFinanceira>> ContasAsync(CancellationToken ct = default) { await Espera.Curta(ct); lock (b.Trava) return b.ContasFinanceiras.ToList(); }
    public async Task<IReadOnlyList<Categoria>> CategoriasAsync(CancellationToken ct = default) { await Espera.Curta(ct); lock (b.Trava) return b.Categorias.OrderBy(c => c.Tipo).ThenBy(c => c.Grupo).ThenBy(c => c.Nome).ToList(); }
    public async Task<IReadOnlyList<CentroDeCusto>> CentrosAsync(CancellationToken ct = default) { await Espera.Curta(ct); lock (b.Trava) return b.Centros.ToList(); }

    public async Task<IReadOnlyList<Contraparte>> ContrapartesAsync(string busca, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava) return b.Contrapartes.Where(c => busca.Length == 0 || c.Nome.Contains(busca, StringComparison.OrdinalIgnoreCase)).OrderBy(c => c.Nome).ToList();
    }

    private static ResultadoDaAcao Salvar<T>(List<T> lista, T item, Func<T, Guid> id, Dictionary<string, string> erros, string feito)
    {
        if (erros.Count > 0) return ResultadoDaAcao.Recusado("Nada foi salvo. Corrija os campos marcados.", erros);
        var i = lista.FindIndex(x => id(x) == id(item));
        if (i < 0) lista.Add(item); else lista[i] = item;
        return ResultadoDaAcao.Feito(feito, id(item));
    }

    public async Task<ResultadoDaAcao> SalvarContaAsync(ContaFinanceira conta, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(conta);
        await Espera.Curta(ct);
        var e = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(conta.Nome)) e[nameof(conta.Nome)] = "Dê um nome que a equipe reconheça (ex.: Banco · conta movimento).";
        lock (b.Trava) return Salvar(b.ContasFinanceiras, conta with { Id = conta.Id == Guid.Empty ? Guid.NewGuid() : conta.Id }, c => c.Id, e, "Conta financeira salva.");
    }

    public async Task<ResultadoDaAcao> SalvarCategoriaAsync(Categoria categoria, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(categoria);
        await Espera.Curta(ct);
        var e = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(categoria.Nome)) e[nameof(categoria.Nome)] = "Informe o nome da categoria.";
        if (string.IsNullOrWhiteSpace(categoria.Grupo)) e[nameof(categoria.Grupo)] = "Informe o grupo (ex.: Ocupação).";
        lock (b.Trava) return Salvar(b.Categorias, categoria with { Id = categoria.Id == Guid.Empty ? Guid.NewGuid() : categoria.Id }, c => c.Id, e, "Categoria salva.");
    }

    public async Task<ResultadoDaAcao> SalvarCentroAsync(CentroDeCusto centro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(centro);
        await Espera.Curta(ct);
        var e = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(centro.Nome)) e[nameof(centro.Nome)] = "Informe o nome do centro de custo.";
        lock (b.Trava) return Salvar(b.Centros, centro with { Id = centro.Id == Guid.Empty ? Guid.NewGuid() : centro.Id }, c => c.Id, e, "Centro de custo salvo.");
    }

    public async Task<ResultadoDaAcao> SalvarContraparteAsync(Contraparte contraparte, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contraparte);
        await Espera.Curta(ct);
        var e = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(contraparte.Nome)) e[nameof(contraparte.Nome)] = "Informe o nome ou a razão social.";
        var digitos = new string((contraparte.Documento ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digitos.Length is not (0 or 11 or 14)) e[nameof(contraparte.Documento)] = "CPF tem 11 números e CNPJ tem 14. Deixe em branco se não souber.";
        // Na criação, o papel decide o tipo, como no motor (cliente = paciente; fornecedor = fornecedor).
        var novo = contraparte.Id == Guid.Empty;
        TipoDeCadastro? jaEra;
        lock (b.Trava) jaEra = b.Contrapartes.FirstOrDefault(x => x.Id == contraparte.Id)?.Tipo;
        var tipo = !novo ? jaEra ?? contraparte.Tipo : contraparte.Papel switch
        {
            PapelDaContraparte.Cliente => TipoDeCadastro.Paciente,
            PapelDaContraparte.Fornecedor => TipoDeCadastro.Fornecedor,
            _ => TipoDeCadastro.Outro
        };
        lock (b.Trava) return Salvar(b.Contrapartes, contraparte with { Id = novo ? Guid.NewGuid() : contraparte.Id, Tipo = tipo, Paciente = novo ? tipo == TipoDeCadastro.Paciente : contraparte.Paciente }, x => x.Id, e, "Cadastro salvo.");
    }

    public async Task<RespostaDeCnpj> ConsultarCnpjAsync(string cnpj, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        var d = new string((cnpj ?? string.Empty).Where(char.IsDigit).ToArray());
        if (d.Length != 14) return new(DesfechoExterno.Recusado, null, "CNPJ precisa de 14 números.");
        if (d.EndsWith("99", StringComparison.Ordinal)) return new(DesfechoExterno.NaoSeSabe, null, "A consulta não respondeu. Tente de novo em alguns minutos ou preencha à mão.");
        return new(DesfechoExterno.Sucesso, new(d, "FORNECEDORA EXEMPLO DE MATERIAIS LTDA", "Fornecedora Exemplo", "Ativa", "Rua das Amostras", "100", null, "Centro", "São Paulo", "SP", "01000-000", null, null), null);
    }
}

/// <summary>
/// Integrações na prévia. O e-mail está no modo Arquivo (o da homologação): o teste "grava" e nada sai. Endereço com
/// "recusa" simula o provedor recusando; com "lento", o envio não confirmado. O último teste vale enquanto a tela estiver aberta.
/// </summary>
public sealed class IntegracoesDaPrevia(BancoDaPrevia b, IUsuarioAtual usuario, IRelogio relogio) : IIntegracoesDaClinica
{
    private const string Remetente = "Clínica Fictícia <financeiro@clinica-ficticia.exemplo>";
    private UltimoTesteDeEmailNaTela? _ultimo;

    private EstadoDoEmail Email()
    {
        var (rotulo, tom) = Ligacoes.IntegracoesSobreOMotor.RotuloDoEmail(SituacaoDoEnvioDeEmail.SoEmArquivo);
        return new(ModoDoEmail.Arquivo, true, Remetente, [], _ultimo, rotulo, tom,
            Ligacoes.IntegracoesSobreOMotor.FraseDoRemetente(SituacaoDoEnvioDeEmail.SoEmArquivo, Remetente));
    }

    public async Task<ConfiguracoesDeIntegracao> LerAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
            return new(Email(), b.Pix, b.Feriados.OrderBy(f => f.Data).ToList(), b.Clinica);
    }

    public async Task<ResultadoDoTesteDeEmail> EnviarEmailDeTesteAsync(string? para, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        var endereco = para?.Trim() ?? string.Empty;
        var arroba = endereco.IndexOf('@', StringComparison.Ordinal);
        if (endereco.Length == 0)
            return new(false, null, "Nada foi enviado.", new Dictionary<string, string> { ["Para"] = "Digite o endereço que vai receber o teste." }, null);
        if (arroba <= 0 || !endereco[arroba..].Contains('.', StringComparison.Ordinal) || endereco.Contains(' ', StringComparison.Ordinal))
            return new(false, null, "Nada foi enviado.", new Dictionary<string, string> { ["Para"] = "Digite um endereço de e-mail válido (um só), como nome@dominio.com.br." }, null);

        var (desfecho, frase) = endereco.Contains("recusa", StringComparison.OrdinalIgnoreCase)
            ? (DesfechoDoTesteDeEmail.Recusado, "O provedor recusou o e-mail de teste. O provedor de e-mail recusou a mensagem. Motivo informado: The domain is not verified.")
            : endereco.Contains("lento", StringComparison.OrdinalIgnoreCase)
                ? (DesfechoDoTesteDeEmail.NaoConfirmado, "Não deu para confirmar o envio (o provedor de e-mail demorou demais para responder). Ele pode ter saído: confira a caixa de entrada antes de testar de novo.")
                : (DesfechoDoTesteDeEmail.Aceito, "Gravado como arquivo na pasta de homologação. Nada foi enviado: abra o arquivo .eml para ver como o e-mail ficou.");
        _ultimo = new(relogio.Agora, usuario.Nome, endereco[0] + "***" + endereco[arroba..], desfecho, frase);
        return new(true, desfecho, frase, new Dictionary<string, string>(), Email());
    }

    public async Task<ResultadoDaAcao> SalvarPixAsync(ChavePixDaClinica pix, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pix);
        await Espera.Curta(ct);
        var e = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(pix.Chave)) e[nameof(pix.Chave)] = "Informe a chave PIX da clínica (CNPJ, e-mail, telefone ou aleatória).";
        if (string.IsNullOrWhiteSpace(pix.NomeDoRecebedor) || pix.NomeDoRecebedor.Length > 25) e[nameof(pix.NomeDoRecebedor)] = "Até 25 letras, sem acento, como aparece no banco.";
        if (string.IsNullOrWhiteSpace(pix.Cidade) || pix.Cidade.Length > 15) e[nameof(pix.Cidade)] = "Até 15 letras, sem acento.";
        if (e.Count > 0) return ResultadoDaAcao.Recusado("Nada foi salvo.", e);
        lock (b.Trava) b.Pix = pix;
        return ResultadoDaAcao.Feito("Chave PIX salva. Os próximos recibos já saem com ela.");
    }

    public async Task<ResultadoDaAcao> SalvarClinicaAsync(DadosDaClinica clinica, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(clinica);
        await Espera.Curta(ct);
        var e = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(clinica.NomeDeExibicao)) e[nameof(clinica.NomeDeExibicao)] = "Informe o nome que aparece no menu, nos recibos e nas mensagens.";
        if (clinica.Cnpj is { Length: > 0 } cnpj && cnpj.Count(char.IsLetterOrDigit) != 14) e[nameof(clinica.Cnpj)] = "O CNPJ tem 14 números.";
        if (clinica.Cnes is { Length: > 0 } cnes && (cnes.Trim().Length != 7 || !cnes.Trim().All(char.IsAsciiDigit))) e[nameof(clinica.Cnes)] = "O CNES tem 7 números (está no cadastro do estabelecimento no CNES/DataSUS).";
        if (e.Count > 0) return ResultadoDaAcao.Recusado("Nada foi salvo.", e);
        lock (b.Trava) b.Clinica = clinica;
        return ResultadoDaAcao.Feito("Dados da clínica salvos. Menu, recibos e mensagens já usam os novos.");
    }

    public async Task<ResultadoDaAcao> AdicionarFeriadoAsync(DateOnly? data, string? nome, TipoDeFeriado? tipo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        var e = new Dictionary<string, string>();
        if (data is null) e["Data"] = "Informe a data.";
        if (string.IsNullOrWhiteSpace(nome)) e["Nome"] = "Informe o nome do feriado.";
        if (tipo is null or TipoDeFeriado.Nacional) e["Tipo"] = "Escolha estadual ou municipal; os nacionais já vêm da lista oficial.";
        if (e.Count > 0) return ResultadoDaAcao.Recusado("Nada foi salvo.", e);
        lock (b.Trava)
        {
            if (b.Feriados.Any(f => f.Data == data)) return ResultadoDaAcao.Recusado("Nada foi salvo.", new Dictionary<string, string> { ["Data"] = "Já há um feriado nessa data." });
            b.Feriados.Add(new(Guid.NewGuid(), data!.Value, nome!.Trim(), tipo!.Value));
        }
        return ResultadoDaAcao.Feito("Feriado salvo. Vencimentos e envios nesse dia passam para o próximo dia útil.");
    }

    public async Task<ResultadoDaAcao> RemoverFeriadoAsync(Guid id, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava) b.Feriados.RemoveAll(f => f.Id == id);
        return ResultadoDaAcao.Feito("Feriado removido.");
    }
}
