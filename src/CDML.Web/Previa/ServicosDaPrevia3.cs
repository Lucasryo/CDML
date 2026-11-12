using System.Text;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Previa;

public sealed class FluxoDaPrevia(BancoDaPrevia b) : IFluxoDeCaixa
{
    public async Task<FluxoEResultado> LerAsync(int ano, int mes, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        var dias = DateTime.DaysInMonth(ano, mes);
        var hoje = b.Hoje;
        var pontos = Enumerable.Range(1, dias).Select(d =>
        {
            var data = new DateOnly(ano, mes, d);
            var passou = data <= hoje;
            var ep = 2400m + (d % 5 * 310.27m);
            var sp = 1100m + (d % 7 * 190.43m);
            return new PontoDoFluxo(data, ep, passou ? Math.Round(ep * (0.82m + (d % 3 * 0.07m)), 2) : 0, sp, passou ? Math.Round(sp * (0.95m + (d % 2 * 0.06m)), 2) : 0);
        }).ToList();
        LinhaDoResultado[] receitas = [new("Receitas de atendimento", "Convênios", 49317.42m), new("Receitas de atendimento", "Consultas particulares", 21608.90m), new("Outras receitas", "Sublocação de sala", 1200.00m)];
        LinhaDoResultado[] despesas = [new("Pessoal", "Repasses", 18432.85m), new("Ocupação", "Aluguel", 1850.00m), new("Ocupação", "Água e energia", 612.37m),
            new("Ocupação", "Telefone e internet", 452.47m), new("Operação", "Materiais", 3184.20m), new("Operação", "Terceiros", 2716.93m), new("Impostos", "Impostos", 4318.60m)];
        var tr = receitas.Sum(r => r.Valor);
        var td = despesas.Sum(r => r.Valor);
        return new(ano, mes, pontos.Sum(p => p.EntradasPrevistas), pontos.Sum(p => p.EntradasRealizadas), pontos.Sum(p => p.SaidasPrevistas), pontos.Sum(p => p.SaidasRealizadas),
            pontos, receitas, despesas, tr, td, tr - td, 38114.06m);
    }

    public async Task<PrevisaoDeCaixa> PrevisaoAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        var saldo = 58204.18m;
        var serie = new List<decimal>();
        var s = saldo;
        for (var d = 1; d <= 90; d++)
        {
            s += (d % 7 == 3 ? 9800m : 1650m) - (d % 30 == 8 ? 21000m : 1100m);
            serie.Add(Math.Round(s, 2));
        }
        HorizonteDaPrevisao H(int n)
        {
            var parte = serie.Take(n).ToList();
            var menor = parte.Min();
            return new(n, Math.Round(n * 2900.33m, 2), Math.Round((n * 2900.33m) - (parte[^1] - saldo), 2), parte[^1], menor, b.Hoje.AddDays(parte.IndexOf(menor) + 1));
        }
        return new(saldo, [H(30), H(60), H(90)], serie);
    }
}

public sealed class FechamentoDaPrevia(BancoDaPrevia b) : IFechamentoDoMes
{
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
            return new(new(false, null, ["Chave do serviço de e-mail (variável Email__Resend__ChaveApi no servidor)", "Endereço do remetente (variável Email__Remetente)", "Domínio do remetente verificado no serviço de e-mail"]),
                b.Pix, b.Feriados.OrderBy(f => f.Data).ToList(), "São Paulo");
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

    public async Task<ResultadoDaAcao> AdicionarFeriadoAsync(DateOnly? data, string? nome, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        var e = new Dictionary<string, string>();
        if (data is null) e["Data"] = "Informe a data.";
        if (string.IsNullOrWhiteSpace(nome)) e["Nome"] = "Informe o nome do feriado.";
        if (e.Count > 0) return ResultadoDaAcao.Recusado("Nada foi salvo.", e);
        lock (b.Trava) b.Feriados.Add(new(Guid.NewGuid(), data!.Value, nome!.Trim()));
        return ResultadoDaAcao.Feito("Feriado salvo. Vencimentos nesse dia passam para o próximo dia útil.");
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
    public async Task<PainelDaCobranca> LerAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var h = b.Hoje;
            List<DevedorNaCobranca> devedores =
            [
                new(Guid.NewGuid(), "CASERV", 1, 5118.64m, 23), new(Guid.NewGuid(), "Carlos Eduardo Silva", 1, 947.80m, 6),
                new(Guid.NewGuid(), "Luciana Pereira", 2, 1340.00m, 41), new(Guid.NewGuid(), "João Vitor Costa", 1, 280.00m, 95),
            ];
            return new(
                [new("1 a 15 dias", 1, 1, 947.80m), new("16 a 30 dias", 1, 1, 5118.64m), new("31 a 60 dias", 1, 2, 1340.00m), new("61 a 90 dias", 0, 0, 0), new("Mais de 90 dias", 1, 1, 280.00m)],
                7686.44m,
                [new(h.AddDays(1), "Maria José Santos", "Lembrete antes do vencimento", CanalDeCobranca.Email, 652.33m, false),
                 new(h.AddDays(1), "José Roberto Alves", "Aviso de vencido", CanalDeCobranca.Email, 418.90m, true),
                 new(h.AddDays(3), "Carlos Eduardo Silva", "Contato por WhatsApp", CanalDeCobranca.TarefaDeWhatsApp, 947.80m, false)],
                b.Tarefas.ToList(), devedores, false);
        }
    }

    public async Task<IReadOnlyList<EtapaDaRegua>> EtapasAsync(CancellationToken ct = default) { await Espera.Curta(ct); lock (b.Trava) return b.Etapas.OrderBy(e => e.DiasDoVencimento).ToList(); }
    public async Task<IReadOnlyList<ModeloDeMensagem>> ModelosAsync(CancellationToken ct = default) { await Espera.Curta(ct); lock (b.Trava) return b.Modelos.ToList(); }

    public string Previa(ModeloDeMensagem modelo)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        return modelo.Corpo.Replace("{nome}", "Maria José Santos", StringComparison.Ordinal).Replace("{valor}", "R$ 652,33", StringComparison.Ordinal)
            .Replace("{vencimento}", Formato.Data(b.Hoje.AddDays(1)), StringComparison.Ordinal).Replace("{descricao}", "parcela 1 de 2", StringComparison.Ordinal)
            .Replace("{pix}", b.Pix.Chave ?? "(chave PIX não cadastrada)", StringComparison.Ordinal);
    }

    public async Task<ResultadoDaAcao> SalvarEtapaAsync(ComandoDeEtapa comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var e = new Dictionary<string, string>();
            var modelo = b.Modelos.FirstOrDefault(m => m.Id == comando.ModeloId);
            if (comando.DiasDoVencimento is not (>= -30 and <= 180)) e[nameof(comando.DiasDoVencimento)] = "De 30 dias antes (−30) a 180 dias depois do vencimento.";
            if (comando.Canal is null) e[nameof(comando.Canal)] = "Escolha o canal.";
            if (modelo is null) e[nameof(comando.ModeloId)] = "Escolha o modelo de mensagem.";
            if (e.Count > 0) return ResultadoDaAcao.Recusado("Nada foi salvo.", e);
            var etapa = new EtapaDaRegua(comando.Id ?? Guid.NewGuid(), comando.DiasDoVencimento!.Value, comando.Canal!.Value, modelo!.Id, modelo.Nome, comando.Ativa);
            var i = b.Etapas.FindIndex(x => x.Id == etapa.Id);
            if (i < 0) b.Etapas.Add(etapa); else b.Etapas[i] = etapa;
            return ResultadoDaAcao.Feito("Etapa salva. Vale para os próximos vencimentos.");
        }
    }

    public async Task<ResultadoDaAcao> SalvarModeloAsync(ModeloDeMensagem modelo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        await Espera.Curta(ct);
        if (string.IsNullOrWhiteSpace(modelo.Corpo)) return ResultadoDaAcao.Recusado("Nada foi salvo.", new Dictionary<string, string> { [nameof(modelo.Corpo)] = "Escreva o texto da mensagem." });
        lock (b.Trava)
        {
            var i = b.Modelos.FindIndex(m => m.Id == modelo.Id);
            if (i < 0) b.Modelos.Add(modelo); else b.Modelos[i] = modelo;
        }
        return ResultadoDaAcao.Feito("Modelo salvo.");
    }

    public async Task<ResultadoDaAcao> MarcarTarefaFeitaAsync(Guid tarefaId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var i = b.Tarefas.FindIndex(t => t.Id == tarefaId);
            if (i < 0) return ResultadoDaAcao.Recusado("Tarefa não encontrada.");
            b.Tarefas[i] = b.Tarefas[i] with { Estado = EstadoDaTarefa.Feita };
            return ResultadoDaAcao.Feito("Marcada como enviada. Fica no histórico do devedor.");
        }
    }

    public async Task<HistoricoDoDevedor?> HistoricoAsync(Guid devedorId, CancellationToken ct = default)
    {
        var painel = await LerAsync(ct);
        var d = painel.Devedores.FirstOrDefault(x => x.Id == devedorId) ?? (painel.Devedores.Count > 0 ? painel.Devedores[0] : null);
        if (d is null) return null;
        var a = b.Agora;
        return new(d,
        [
            new(a.AddDays(-d.DiasDeAtraso - 3), "Lembrete antes do vencimento", CanalDeCobranca.Email, DesfechoDoEnvio.Enviado, "entregue ao provedor"),
            new(a.AddDays(-d.DiasDeAtraso + 1), "Aviso de vencido", CanalDeCobranca.Email, DesfechoDoEnvio.NaoSeSabe, "o provedor não respondeu; não reenviado"),
            new(a.AddDays(-Math.Max(0, d.DiasDeAtraso - 7)), "Contato por WhatsApp", CanalDeCobranca.TarefaDeWhatsApp, DesfechoDoEnvio.TarefaPendente, null),
        ]);
    }
}
