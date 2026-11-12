using System.Text;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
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
                    b.Contas.Any(c => c.Situacao == SituacaoDaConta.AguardandoAprovacao) ? "1 conta aguardando aprovação" : null, "pagar"),
            ];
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
        return ResultadoDaAcao.Feito(feito);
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
        lock (b.Trava) return Salvar(b.Contrapartes, contraparte with { Id = contraparte.Id == Guid.Empty ? Guid.NewGuid() : contraparte.Id }, x => x.Id, e, "Cadastro salvo.");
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

public sealed class IntegracoesDaPrevia(BancoDaPrevia b) : IIntegracoesDaClinica
{
    public async Task<ConfiguracoesDeIntegracao> LerAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
            return new(new(ModoDoEmail.Desligado, false, null,
                [
                    new("Conta no Resend", "contratação pelo dono", SituacaoDoRequisito.Falta),
                    new("Domínio de envio verificado", "registros SPF e DKIM no DNS do domínio da clínica; conferido no painel do Resend", SituacaoDoRequisito.NaoVerificado),
                    new("Chave de API guardada no cofre", "variável Email__Resend__ChaveApi no servidor; nunca em tela ou planilha", SituacaoDoRequisito.Falta),
                    new("Remetente", "variável Email__Remetente, ex.: financeiro@ (domínio da clínica)", SituacaoDoRequisito.Falta),
                ]),
                b.Pix, b.Feriados.OrderBy(f => f.Data).ToList(), b.Clinica);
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
        if (clinica.Cnpj is { Length: > 0 } cnpj && cnpj.Count(char.IsDigit) != 14) e[nameof(clinica.Cnpj)] = "O CNPJ tem 14 números.";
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

public sealed class ReguaDaPrevia(BancoDaPrevia b) : IReguaDeCobranca
{
    private static readonly string[] Agressivas = ["calote", "devedor", "processo", "justiça", "nome sujo", "último aviso", "protesto"];

    public async Task<ConfiguracaoDaReguaNaTela> ConfiguracaoAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
            return new(b.ReguaLigada, b.InicioDoEnvio, b.FimDoEnvio, 2, false,
                ["Dados da clínica incompletos: razão social, CNPJ e endereço. Sem eles nenhuma mensagem sai ao paciente (CDC art. 42-A) e cada etapa vira tarefa da equipe."],
                b.Etapas.OrderBy(e => e.Dias).Select(e => e with { AvisosDeTom = Avisos(e.Texto) }).ToList(), BancoDaPrevia.Variaveis);
    }

    private static List<string> Avisos(string texto)
    {
        var avisos = new List<string>();
        var palavras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length > 3 && p.All(char.IsLetter));
        if (palavras.Any(p => p.All(char.IsUpper) && p != "PARAR" && p != "PIX")) avisos.Add("Há palavras em caixa alta: soa como grito.");
        var agressiva = Agressivas.FirstOrDefault(a => texto.Contains(a, StringComparison.OrdinalIgnoreCase));
        if (agressiva is not null) avisos.Add($"Tom agressivo: \"{agressiva}\". Prefira um convite a combinar.");
        return avisos;
    }

    public async Task<PreviaDaEtapa> PreviaAsync(ComandoDeEtapa etapa, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(etapa);
        await Task.Yield();
        static string Trocar(string t) => t.Replace("{primeiro_nome}", "Maria", StringComparison.Ordinal).Replace("{valor}", "R$ 652,33", StringComparison.Ordinal)
            .Replace("{vencimento}", "13/11/2026", StringComparison.Ordinal).Replace("{dias_em_atraso}", "6", StringComparison.Ordinal).Replace("{parcelas}", "1", StringComparison.Ordinal)
            .Replace("{pix_copia_e_cola}", "00020101021126…(exemplo)", StringComparison.Ordinal).Replace("{clinica}", "Clínica CDML", StringComparison.Ordinal)
            .Replace("{telefone_clinica}", "(00) 0000-0000", StringComparison.Ordinal);
        var texto = etapa.Texto ?? string.Empty;
        var erros = System.Text.RegularExpressions.Regex.Matches(texto, @"\{[a-z_]+\}").Select(m => m.Value).Where(v => !BancoDaPrevia.Variaveis.Contains(v)).Distinct()
            .Select(v => v == "{descricao}" ? "A variável {descricao} não existe: a descrição do serviço pode revelar dado de saúde." : $"A variável {v} não existe.").ToList();
        if (etapa.Canal != CanalDeCobranca.AvisoInterno && !texto.Contains("PARAR", StringComparison.Ordinal)) erros.Add("Toda mensagem ao paciente diz como parar de receber: inclua \"responda PARAR\".");
        return new(Trocar(etapa.Assunto ?? string.Empty), Trocar(texto), erros, Avisos(texto));
    }

    public async Task<ResultadoDaAcao> LigarAsync(bool ligada, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava) b.ReguaLigada = ligada;
        return ResultadoDaAcao.Feito(ligada ? "Régua ligada. Os envios começam no próximo dia útil, dentro da janela." : "Régua desligada. Nada sai até ligar de novo.");
    }

    public async Task<ResultadoDaAcao> DefinirHorarioAsync(TimeOnly? inicio, TimeOnly? fim, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (inicio is not { } i || fim is not { } f || i < new TimeOnly(8, 0) || f > new TimeOnly(20, 0) || i >= f)
            return ResultadoDaAcao.Recusado("O horário não mudou.", new Dictionary<string, string> { ["Horario"] = "Entre 8h e 20h, com o início antes do fim." });
        lock (b.Trava) { b.InicioDoEnvio = i; b.FimDoEnvio = f; }
        return ResultadoDaAcao.Feito($"Envios das {i:HH\\:mm} às {f:HH\\:mm}, só em dia útil.");
    }

    public async Task<ResultadoDaAcao> SalvarEtapaAsync(ComandoDeEtapa etapa, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(etapa);
        var previa = await PreviaAsync(etapa, ct);
        var e = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(etapa.Nome)) e["Nome"] = "Dê um nome à etapa.";
        if (etapa.Dias is not (>= -30 and <= 180)) e["Dias"] = "De 30 dias antes (−30) a 180 dias depois do vencimento.";
        if (etapa.Canal is null) e["Canal"] = "Escolha o canal.";
        if (etapa.Canal == CanalDeCobranca.Email && string.IsNullOrWhiteSpace(etapa.Assunto)) e["Assunto"] = "E-mail precisa de assunto.";
        if (string.IsNullOrWhiteSpace(etapa.Texto)) e["Texto"] = "Escreva a mensagem.";
        else if (previa.Erros.Count > 0) e["Texto"] = previa.Erros[0];
        if (e.Count > 0) return ResultadoDaAcao.Recusado("Nada foi salvo.", e);
        lock (b.Trava)
        {
            var dias = etapa.Dias!.Value;
            var nova = new EtapaDaRegua(etapa.Id ?? Guid.NewGuid(), etapa.Nome!.Trim(), dias, dias == 0 ? "no vencimento" : dias < 0 ? $"{-dias} dias antes do vencimento" : $"{dias} dias depois do vencimento",
                etapa.Canal!.Value, true, etapa.Assunto ?? string.Empty, etapa.Texto!.Trim(), []);
            var i = b.Etapas.FindIndex(x => x.Id == nova.Id);
            if (i < 0) b.Etapas.Add(nova); else b.Etapas[i] = nova with { Ligada = b.Etapas[i].Ligada };
        }
        return ResultadoDaAcao.Feito("Etapa salva. Vale para os próximos envios.");
    }

    public async Task<ResultadoDaAcao> LigarEtapaAsync(Guid etapaId, bool ligada, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var i = b.Etapas.FindIndex(x => x.Id == etapaId);
            if (i < 0) return ResultadoDaAcao.Recusado("Etapa não encontrada.");
            b.Etapas[i] = b.Etapas[i] with { Ligada = ligada };
        }
        return ResultadoDaAcao.Feito(ligada ? "Etapa ligada." : "Etapa desligada.");
    }

    public async Task<PainelDeInadimplencia> InadimplenciaAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            string[] faixas = ["1 a 5 dias", "6 a 15 dias", "16 a 30 dias", "31 a 60 dias", "Acima de 60 dias"];
            return new(b.Devedores.Sum(d => d.Valor), b.Devedores.Count,
                faixas.Select(f => new FaixaDeAtraso(f, b.Devedores.Count(d => d.Faixa == f), b.Devedores.Where(d => d.Faixa == f).Sum(d => d.Parcelas), b.Devedores.Where(d => d.Faixa == f).Sum(d => d.Valor))).ToList(),
                b.Devedores.OrderByDescending(d => d.DiasDeAtraso).ToList());
        }
    }

    public async Task<ProximosEnvios> ProximosEnviosAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        static DateOnly Util(DateOnly d) => d.DayOfWeek switch { DayOfWeek.Saturday => d.AddDays(2), DayOfWeek.Sunday => d.AddDays(1), _ => d };
        lock (b.Trava)
            return new(b.ReguaLigada,
                b.Devedores.Where(d => d.ProximaEtapa is not null && d.ProximaEtapaEm is not null && d.PausadaAte is null)
                    .Select(d => new EnvioPrevisto(Util(d.ProximaEtapaEm!.Value), d.Id, d.Nome, d.ProximaEtapa!, d.ProximaEtapa == "Primeiro contato" ? CanalDeCobranca.TarefaDeWhatsApp : CanalDeCobranca.Email, d.Valor, null))
                    .OrderBy(e => e.Data).ToList(),
                b.Devedores.Where(d => d.PausadaAte is not null).Select(d => new ForaDaRegua(b.Hoje.AddDays(1), d.Nome, $"pausada até {Formato.Data(d.PausadaAte!.Value)}: {d.MotivoDaPausa}")).ToList());
    }

    public async Task<IReadOnlyList<TarefaDeWhatsApp>> TarefasAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava) return b.Tarefas.ToList();
    }

    private ResultadoDaAcao Concluir(Guid tarefaId, string situacao, string tom, string? detalhe, string feito)
    {
        lock (b.Trava)
        {
            var t = b.Tarefas.FirstOrDefault(x => x.Id == tarefaId);
            if (t is null) return ResultadoDaAcao.Recusado("Tarefa não encontrada.");
            b.Tarefas.Remove(t);
            b.Envios.Add((t.DevedorId, new(b.Agora, t.Etapa, CanalDeCobranca.TarefaDeWhatsApp, situacao, tom, BancoDaPrevia.Usuaria, detalhe)));
            return ResultadoDaAcao.Feito(feito);
        }
    }

    public async Task<ResultadoDaAcao> MarcarEnviadaAsync(Guid tarefaId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        return Concluir(tarefaId, "Feito pela equipe", "sucesso", null, "Marcada como enviada. Fica no histórico do devedor, com quem marcou.");
    }

    public async Task<ResultadoDaAcao> MarcarNaoConseguiuAsync(Guid tarefaId, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi registrado.", new Dictionary<string, string> { ["Motivo"] = "Diga o que aconteceu (número errado, não atendeu…)." });
        return Concluir(tarefaId, "A equipe não conseguiu", "atencao", motivo.Trim(), "Registrado. A régua segue para a próxima etapa.");
    }

    public async Task<ResultadoDaAcao> RegistrarPromessaAsync(Guid devedorId, DateOnly? ate, string? observacao, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (ate is not { } d || d <= b.Hoje) return ResultadoDaAcao.Recusado("Nada foi registrado.", new Dictionary<string, string> { ["Ate"] = "Informe a data prometida (depois de hoje)." });
        lock (b.Trava)
        {
            var i = b.Devedores.FindIndex(x => x.Id == devedorId);
            if (i < 0) return ResultadoDaAcao.Recusado("Devedor não encontrado.");
            b.Devedores[i] = b.Devedores[i] with { PausadaAte = d, MotivoDaPausa = "Promessa de pagamento" };
            b.Pausas.Add((devedorId, new(d, "Promessa de pagamento", BancoDaPrevia.Usuaria, true)));
            b.Tarefas.RemoveAll(t => t.DevedorId == devedorId);
        }
        return ResultadoDaAcao.Feito($"Promessa registrada: a régua pausa até {Formato.Data(d)}.");
    }

    public async Task<HistoricoDoDevedor?> HistoricoAsync(Guid devedorId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
            return b.Devedores.Any(d => d.Id == devedorId)
                ? new(devedorId, b.Envios.Where(e => e.DevedorId == devedorId).Select(e => e.Envio).OrderByDescending(e => e.Quando).ToList(),
                    b.Pausas.Where(p => p.DevedorId == devedorId).Select(p => p.Pausa).ToList(), b.Devedores.First(d => d.Id == devedorId).PediuParaNaoReceber)
                : null;
    }
}
