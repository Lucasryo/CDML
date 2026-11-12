using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// O "banco" da prévia: listas em memória com dados FICTÍCIOS (pessoas, convênios, bancos e valores
/// inventados), datas relativas ao dia de hoje. Um por processo, para a ação feita numa tela aparecer
/// na outra. NÃO é o motor financeiro: só imita as respostas dele para as telas serem vistas e testadas.
/// </summary>
public sealed class BancoDaPrevia
{
    public BancoDaPrevia(IRelogio relogio)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        Hoje = relogio.Hoje;
        Agora = relogio.Agora;
        Semear();
    }

    public DateOnly Hoje { get; }
    public DateOnly InicioDoMes => new(Hoje.Year, Hoje.Month, 1);
    public DateTimeOffset Agora { get; }
    public object Trava { get; } = new();

    public List<TituloAReceber> Titulos { get; } = [];
    public Dictionary<Guid, List<EventoDoTitulo>> Historicos { get; } = [];
    public List<ContaAPagar> Contas { get; } = [];
    public List<ContaRecorrente> Recorrentes { get; } = [];
    public List<ContaFinanceira> ContasFinanceiras { get; } = [];
    public List<Categoria> Categorias { get; } = [];
    public List<CentroDeCusto> Centros { get; } = [];
    public List<Contraparte> Contrapartes { get; } = [];
    public List<ParDaConciliacao> Pares { get; } = [];
    public List<MovimentoDeCaixa> MovimentosDoCaixa { get; } = [];
    public EstadoDoCaixa EstadoDoCaixa { get; set; } = EstadoDoCaixa.NaoAberto;
    public decimal SaldoInicialDoCaixa { get; set; }
    public decimal? ContadoNoFechamento { get; set; }
    public string? JustificativaDoCaixa { get; set; }
    public HashSet<(int Ano, int Mes)> MesesFechados { get; } = [];
    public ChavePixDaClinica Pix { get; set; } = new("financeiro@clinicacdml.exemplo", "CLINICA CDML", "SAO PAULO");
    public List<FeriadoMunicipal> Feriados { get; } = [];
    public List<EtapaDaRegua> Etapas { get; } = [];
    public List<ModeloDeMensagem> Modelos { get; } = [];
    public List<TarefaDeWhatsApp> Tarefas { get; } = [];
    public List<DevedorNaCobranca> Devedores { get; } =
    [
        new(Guid.NewGuid(), "CASERV", 1, 5118.64m, 23), new(Guid.NewGuid(), "Carlos Eduardo Silva", 1, 947.80m, 6),
        new(Guid.NewGuid(), "Luciana Pereira", 2, 1340.00m, 41), new(Guid.NewGuid(), "João Vitor Costa", 1, 280.00m, 95),
    ];

    public const string Usuaria = "Camila Rodrigues";

    public Guid ContaMovimento { get; private set; }
    public Guid ContaCaixa { get; private set; }

    public SituacaoDoTitulo SituacaoDe(DateOnly vencimento, decimal valor, decimal recebido)
    {
        if (recebido >= valor) return SituacaoDoTitulo.Recebido;
        if (recebido > 0) return SituacaoDoTitulo.RecebidoEmParte;
        if (vencimento < Hoje) return SituacaoDoTitulo.Vencido;
        return vencimento == Hoje ? SituacaoDoTitulo.VenceHoje : SituacaoDoTitulo.EmAberto;
    }

    public SituacaoDaConta SituacaoDaContaEm(DateOnly vencimento) =>
        vencimento < Hoje ? SituacaoDaConta.Vencida : vencimento == Hoje ? SituacaoDaConta.VenceHoje : SituacaoDaConta.EmAberto;

    private void Semear()
    {
        ContaMovimento = Guid.NewGuid();
        ContaCaixa = Guid.NewGuid();
        ContasFinanceiras.AddRange(
        [
            new(ContaMovimento, "Banco Pioneiro · conta movimento", TipoDeContaFinanceira.ContaCorrente, "Banco Pioneiro", "0001", "12345-6", 41280.00m, InicioDoMes, true),
            new(ContaCaixa, "Caixa da recepção", TipoDeContaFinanceira.Caixa, null, null, null, 300.00m, InicioDoMes, true),
            new(Guid.NewGuid(), "Coop. de Crédito Centro · aplicação", TipoDeContaFinanceira.Aplicacao, "Coop. de Crédito Centro", "0042", "98765-0", 15000.00m, InicioDoMes, true),
        ]);
        foreach (var (nome, tipo, grupo) in new[]
        {
            ("Consultas particulares", TipoDeCategoria.Receita, "Receitas de atendimento"), ("Convênios", TipoDeCategoria.Receita, "Receitas de atendimento"),
            ("Sublocação de sala", TipoDeCategoria.Receita, "Outras receitas"), ("Aluguel", TipoDeCategoria.Despesa, "Ocupação"),
            ("Água e energia", TipoDeCategoria.Despesa, "Ocupação"), ("Telefone e internet", TipoDeCategoria.Despesa, "Ocupação"),
            ("Materiais", TipoDeCategoria.Despesa, "Operação"), ("Terceiros", TipoDeCategoria.Despesa, "Operação"),
            ("Repasses", TipoDeCategoria.Despesa, "Pessoal"), ("Impostos", TipoDeCategoria.Despesa, "Impostos"),
            ("Equipamentos", TipoDeCategoria.Despesa, "Operação"),
        })
        {
            Categorias.Add(new(Guid.NewGuid(), nome, tipo, grupo, true));
        }
        Centros.AddRange([new(Guid.NewGuid(), "Consultório 1", true), new(Guid.NewGuid(), "Consultório 2", true), new(Guid.NewGuid(), "Administrativo", true)]);
        foreach (var (nome, doc, papel, tel) in new[]
        {
            ("Ana Paula Ferreira", "000.000.001-91", PapelDaContraparte.Cliente, "(11) 90000-0001"),
            ("Carlos Eduardo Silva", "000.000.002-72", PapelDaContraparte.Cliente, "(11) 90000-0002"),
            ("José Roberto Alves", "000.000.003-53", PapelDaContraparte.Cliente, null),
            ("Maria José Santos", "000.000.004-34", PapelDaContraparte.Cliente, "(11) 90000-0004"),
            ("Medivale", "00.000.000/0001-91", PapelDaContraparte.Cliente, null),
            ("Altamar Seguradora", "00.000.000/0002-72", PapelDaContraparte.Cliente, null),
            ("CASERV", "00.000.000/0003-53", PapelDaContraparte.Cliente, null),
            ("Imobiliária Ponto Certo", "00.000.000/0004-34", PapelDaContraparte.Fornecedor, null),
            ("Distribuidora Medilar", "00.000.000/0005-15", PapelDaContraparte.Fornecedor, null),
            ("Laboratório Biocentro", "00.000.000/0006-04", PapelDaContraparte.Fornecedor, null),
        })
        {
            Contrapartes.Add(new(Guid.NewGuid(), nome, doc, papel, null, tel, "São Paulo", true));
        }

        void Titulo(int dias, string quem, string desc, OrigemDoTitulo origem, decimal valor, decimal recebido = 0)
        {
            var venc = Hoje.AddDays(dias);
            var t = new TituloAReceber(Guid.NewGuid(), Guid.NewGuid(), venc, quem, desc, origem, valor, recebido, valor - recebido, SituacaoDe(venc, valor, recebido));
            Titulos.Add(t);
            var h = new List<EventoDoTitulo> { new(Agora.AddDays(-10), $"Lançado · {desc}", Usuaria, true) };
            if (recebido > 0) h.Add(new(Agora.AddDays(-7), $"Recebido {Design.Formato.Dinheiro(recebido)} · Pix", "Banco Pioneiro · conferido no extrato", true));
            h.Add(new(venc.ToDateTime(TimeOnly.MinValue), $"Vencimento {Design.Formato.Data(venc)}", "aviso no dia do vencimento", false));
            Historicos[t.Id] = h;
        }
        Titulo(-23, "CASERV", "Convênio · lote 0398", OrigemDoTitulo.Convenio, 5118.64m);
        Titulo(-6, "Carlos Eduardo Silva", "Particular · recibo 1182", OrigemDoTitulo.Particular, 947.80m);
        Titulo(0, "Ana Paula Ferreira", "Particular · recibo 1204", OrigemDoTitulo.Particular, 1287.50m, 487.50m);
        Titulo(0, "Medivale", "Convênio · lote 0409", OrigemDoTitulo.Convenio, 2936.15m);
        Titulo(0, "José Roberto Alves", "Particular · parcela 2 de 3", OrigemDoTitulo.Particular, 418.90m);
        Titulo(1, "Maria José Santos", "Particular · parcela 1 de 2", OrigemDoTitulo.Particular, 652.33m);
        Titulo(4, "Altamar Seguradora", "Convênio · lote 0411", OrigemDoTitulo.Convenio, 8615.50m);
        Titulo(8, "Medivale", "Convênio · lote 0412", OrigemDoTitulo.Convenio, 5517.29m);
        Titulo(13, "Sublocação de sala", "Aluguel · Dra. Juliana Martins", OrigemDoTitulo.OutrasReceitas, 1200.00m);
        Titulo(18, "Plena Clin", "Convênio · lote 0414", OrigemDoTitulo.Convenio, 3209.87m);
        Titulo(-12, "Fernanda Oliveira", "Particular · recibo 1150", OrigemDoTitulo.Particular, 380.00m, 380.00m);

        void Conta(int dias, string credor, string desc, string cat, string parcela, decimal valor, bool recorrente = false, SituacaoDaConta? sit = null)
            => Contas.Add(new(Guid.NewGuid(), Guid.NewGuid(), Hoje.AddDays(dias), credor, desc, cat, parcela, valor, sit ?? SituacaoDaContaEm(Hoje.AddDays(dias)), recorrente));
        Conta(-6, "Laboratório Biocentro", "Exames terceirizados · mês anterior", "Terceiros", "única", 478.35m);
        Conta(-3, "Lavanderia Higitex", "Enxoval · 2ª quinzena", "Terceiros", "única", 312.80m);
        Conta(-2, "NetFibra Telecom", "Internet", "Telefone e internet", "todo mês", 452.47m, true);
        Conta(0, "Imobiliária Ponto Certo", "Aluguel", "Aluguel", "todo mês", 1850.00m, true);
        Conta(0, "Distribuidora Medilar", "Material de consumo · pedido 8841", "Materiais", "1 de 2", 315.40m);
        Conta(0, "Concessionária de energia", "Energia", "Água e energia", "todo mês", 152.46m, true);
        Conta(8, "Dra. Patrícia Gomes", "Repasse do mês anterior", "Repasses", "única", 8713.42m, sit: SituacaoDaConta.AguardandoAprovacao);
        Conta(8, "Receita municipal", "Imposto sobre serviços", "Impostos", "única", 2318.60m);
        Conta(13, "Equipamed Locações", "Aparelho de ultrassom", "Equipamentos", "4 de 12", 1287.90m);
        Conta(-15, "Papelaria Central", "Material de escritório", "Materiais", "única", 96.70m, sit: SituacaoDaConta.Paga);

        Recorrentes.AddRange(
        [
            new(Guid.NewGuid(), "Imobiliária Ponto Certo", "Aluguel", "Aluguel", 1850.00m, Hoje.Day, FrequenciaDaRecorrencia.Mensal, Hoje.AddMonths(1), true),
            new(Guid.NewGuid(), "NetFibra Telecom", "Internet", "Telefone e internet", 452.47m, Math.Max(1, Hoje.AddDays(-2).Day), FrequenciaDaRecorrencia.Mensal, Hoje.AddMonths(1).AddDays(-2), true),
            new(Guid.NewGuid(), "Concessionária de energia", "Energia", "Água e energia", 152.46m, Hoje.Day, FrequenciaDaRecorrencia.Mensal, Hoje.AddMonths(1), true),
            new(Guid.NewGuid(), "Contabilidade Exata", "Honorários do contador", "Terceiros", 890.00m, 5, FrequenciaDaRecorrencia.Mensal, InicioDoMes.AddMonths(1).AddDays(4), false),
        ]);

        void Par(int dias, string desc, decimal valor, EstadoDoPar estado, string? lanc = null, string? apoio = null, string? regra = null)
            => Pares.Add(new(Guid.NewGuid(), new(Guid.NewGuid(), Hoje.AddDays(dias), desc, valor),
                lanc is null ? null : new(Guid.NewGuid(), lanc, valor, apoio ?? string.Empty), estado, regra));
        Par(-9, "PIX RECEBIDO C E SILVA", 960.00m, EstadoDoPar.Conciliado, "Carlos Eduardo Silva · recibo 1176", "Contas a receber · Pix");
        Par(-8, "PAG BOLETO DISTRIB MEDILAR", -315.40m, EstadoDoPar.Conciliado, "Distribuidora Medilar · pedido 8790", "Contas a pagar · boleto");
        Par(-7, "PIX RECEBIDO ANA P FERREIRA", 487.50m, EstadoDoPar.Sugerido, "Ana Paula Ferreira · recibo 1204 (parcial)", "Contas a receber · valor e nome iguais");
        Par(-5, "TED MEDIVALE SAUDE", 4318.27m, EstadoDoPar.Sugerido, "Medivale · lote 0402", "Contas a receber · valor igual, data 2 dias depois");
        Par(-4, "TARIFA PACOTE SERVICOS", -64.90m, EstadoDoPar.Sugerido, "Tarifa bancária", "Regra: tarifa do Banco Pioneiro", "TARIFA → Tarifas bancárias");
        Par(-3, "PAG CONTA ENERGIA", -152.46m, EstadoDoPar.Conciliado, "Concessionária de energia", "Contas a pagar · débito automático");
        Par(-2, "PIX RECEBIDO M J SANTOS", 290.00m, EstadoDoPar.SemPar);
        Par(-2, "DEP DINHEIRO AG 0001", 1200.00m, EstadoDoPar.SemPar);
        Par(-1, "PAG BOLETO 34191.79001", -478.35m, EstadoDoPar.SemPar);

        MovimentosDoCaixa.Clear();
        Feriados.Add(new(Guid.NewGuid(), new DateOnly(Hoje.Year, 1, 25), "Aniversário da cidade"));
        Feriados.Add(new(Guid.NewGuid(), new DateOnly(Hoje.Year, 11, 20), "Dia da Consciência Negra (municipal)"));

        var lembrete = new ModeloDeMensagem(Guid.NewGuid(), "Lembrete antes do vencimento", "Lembrete: {valor} vence em {vencimento}",
            "Olá, {nome}. Lembramos que o valor de {valor} referente a {descricao} vence em {vencimento}. Pix: {pix}. Clínica CDML.",
            ["{nome}", "{valor}", "{vencimento}", "{descricao}", "{pix}"]);
        var vencido = new ModeloDeMensagem(Guid.NewGuid(), "Aviso de vencido", "Pagamento em aberto: {valor}",
            "Olá, {nome}. Não identificamos o pagamento de {valor} ({descricao}), vencido em {vencimento}. Se já pagou, desconsidere. Pix: {pix}.",
            ["{nome}", "{valor}", "{vencimento}", "{descricao}", "{pix}"]);
        var whats = new ModeloDeMensagem(Guid.NewGuid(), "Contato por WhatsApp", null,
            "Olá, {nome}, tudo bem? Aqui é do financeiro da Clínica CDML. Consta em aberto {valor} ({descricao}), vencido em {vencimento}. Posso enviar o Pix?",
            ["{nome}", "{valor}", "{vencimento}", "{descricao}"]);
        Modelos.AddRange([lembrete, vencido, whats]);
        Etapas.AddRange(
        [
            new(Guid.NewGuid(), -3, CanalDeCobranca.Email, lembrete.Id, lembrete.Nome, true),
            new(Guid.NewGuid(), 1, CanalDeCobranca.Email, vencido.Id, vencido.Nome, true),
            new(Guid.NewGuid(), 7, CanalDeCobranca.TarefaDeWhatsApp, whats.Id, whats.Nome, true),
            new(Guid.NewGuid(), 30, CanalDeCobranca.TarefaDeWhatsApp, whats.Id, whats.Nome, false),
        ]);
        Tarefas.Add(new(Guid.NewGuid(), Hoje, "Carlos Eduardo Silva", "(11) 90000-0002",
            "Olá, Carlos Eduardo Silva, tudo bem? Aqui é do financeiro da Clínica CDML. Consta em aberto R$ 947,80 (recibo 1182), vencido há 6 dias. Posso enviar o Pix?", 947.80m, EstadoDaTarefa.Pendente));
        Tarefas.Add(new(Guid.NewGuid(), Hoje, "José Roberto Alves", null,
            "Olá, José Roberto Alves, tudo bem? Aqui é do financeiro da Clínica CDML. Consta em aberto R$ 418,90 (parcela 2 de 3), vence hoje. Posso enviar o Pix?", 418.90m, EstadoDaTarefa.Pendente));
    }
}
