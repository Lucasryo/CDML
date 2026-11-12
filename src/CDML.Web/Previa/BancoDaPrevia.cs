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
    public HashSet<(int Ano, int Mes)> MesesFechados { get; } = [(2026, 8), (2026, 9)];
    public ChavePixDaClinica Pix { get; set; } = new("financeiro@clinicacdml.exemplo", "CLINICA CDML", "SAO PAULO");
    public List<FeriadoNaTela> Feriados { get; } = [];

    /// <summary>Dados fictícios da clínica; razão social e CNPJ em branco para mostrar a pendência (CDC art. 42-A).</summary>
    public DadosDaClinica Clinica { get; set; } = new(null, "Clínica CDML", null, "Rua das Amostras, 100 · Centro · Cidade Exemplo", "(00) 0000-0000");
    public List<EtapaDaRegua> Etapas { get; } = [];
    public bool ReguaLigada { get; set; }
    public TimeOnly InicioDoEnvio { get; set; } = new(9, 0);
    public TimeOnly FimDoEnvio { get; set; } = new(18, 0);
    public List<TarefaDeWhatsApp> Tarefas { get; } = [];
    public List<(Guid DevedorId, EnvioRealizado Envio)> Envios { get; } = [];
    public List<(Guid DevedorId, PausaNaTela Pausa)> Pausas { get; } = [];
    public List<DevedorNaCobranca> Devedores { get; } = [];

    /// <summary>As variáveis que a mensagem aceita (decisão: sem descrição do serviço, que pode revelar dado de saúde).</summary>
    public static readonly IReadOnlyList<string> Variaveis = ["{primeiro_nome}", "{valor}", "{vencimento}", "{dias_em_atraso}", "{parcelas}", "{pix_copia_e_cola}", "{clinica}", "{telefone_clinica}"];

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
        Feriados.AddRange(
        [
            new(null, new DateOnly(Hoje.Year, 11, 15), "Proclamação da República", TipoDeFeriado.Nacional),
            new(null, new DateOnly(Hoje.Year, 11, 20), "Dia Nacional de Zumbi e da Consciência Negra", TipoDeFeriado.Nacional),
            new(null, new DateOnly(Hoje.Year, 12, 25), "Natal", TipoDeFeriado.Nacional),
            new(null, new DateOnly(Hoje.Year + 1, 1, 1), "Confraternização Universal", TipoDeFeriado.Nacional),
            new(Guid.NewGuid(), new DateOnly(Hoje.Year, 12, 8), "Padroeira do município (exemplo)", TipoDeFeriado.Municipal),
            new(Guid.NewGuid(), new DateOnly(Hoje.Year + 1, 1, 25), "Aniversário da cidade (exemplo)", TipoDeFeriado.Municipal),
            new(Guid.NewGuid(), new DateOnly(Hoje.Year + 1, 4, 23), "Data estadual (exemplo)", TipoDeFeriado.Estadual),
        ]);

        // Cadência padrão decidida: −3 e-mail, 0 e-mail, +5 WhatsApp, +12 e-mail, +20 WhatsApp, +30 aviso interno. A régua nasce desligada.
        void Etapa(string nome, int dias, CanalDeCobranca canal, string assunto, string texto)
            => Etapas.Add(new(Guid.NewGuid(), nome, dias, dias == 0 ? "no vencimento" : dias < 0 ? $"{-dias} dias antes do vencimento" : $"{dias} dias depois do vencimento",
                canal, true, assunto, texto, []));
        const string Parar = " Para não receber mais estas mensagens, responda PARAR.";
        Etapa("Lembrete", -3, CanalDeCobranca.Email, "Lembrete: {valor} vence em {vencimento}", "Olá, {primeiro_nome}. Lembramos que {valor} vence em {vencimento}. PIX copia e cola: {pix_copia_e_cola}. {clinica}, {telefone_clinica}." + Parar);
        Etapa("Vencimento", 0, CanalDeCobranca.Email, "Hoje vence {valor}", "Olá, {primeiro_nome}. Hoje vence {valor}. PIX copia e cola: {pix_copia_e_cola}. Se já pagou, desconsidere. {clinica}." + Parar);
        Etapa("Primeiro contato", 5, CanalDeCobranca.TarefaDeWhatsApp, string.Empty, "Olá, {primeiro_nome}, tudo bem? Aqui é do financeiro da {clinica}. Consta em aberto {valor}, vencido há {dias_em_atraso} dias. Posso enviar o PIX?" + Parar);
        Etapa("Segundo aviso", 12, CanalDeCobranca.Email, "Pagamento em aberto: {valor}", "Olá, {primeiro_nome}. Não identificamos o pagamento de {valor}, vencido em {vencimento} ({parcelas} parcela). Fale com a gente: {telefone_clinica}." + Parar);
        Etapa("Segundo contato", 20, CanalDeCobranca.TarefaDeWhatsApp, string.Empty, "Olá, {primeiro_nome}. Seguimos com {valor} em aberto há {dias_em_atraso} dias. Podemos combinar uma data?" + Parar);
        Etapa("Aviso à gestão", 30, CanalDeCobranca.AvisoInterno, string.Empty, "{primeiro_nome}: {valor} em aberto há {dias_em_atraso} dias. Decidir o próximo passo.");

        DevedorNaCobranca D(string nome, int parcelas, decimal valor, int dias, string faixa, string? proxima, int? emDias, DateOnly? pausa = null, string? motivo = null)
            => new(Guid.NewGuid(), nome, parcelas, valor, dias, faixa, pausa, motivo, false, proxima, emDias is { } e ? Hoje.AddDays(e) : null);
        Devedores.AddRange(
        [
            D("Carlos Eduardo Silva", 1, 947.80m, 6, "6 a 15 dias", "Segundo aviso", 6),
            D("Luciana Pereira", 2, 1340.00m, 41, "31 a 60 dias", null, null, Hoje.AddDays(8), "Promessa de pagamento"),
            D("João Vitor Costa", 1, 280.00m, 95, "Acima de 60 dias", null, null),
            D("Fernanda Oliveira", 1, 412.30m, 3, "1 a 5 dias", "Primeiro contato", 2),
        ]);
        var carlos = Devedores[0];
        Tarefas.Add(new(Guid.NewGuid(), carlos.Id, Hoje, carlos.Nome, "(00) 90000-0002", "https://wa.me/5500900000002",
            "Olá, Carlos, tudo bem? Aqui é do financeiro da Clínica CDML. Consta em aberto R$ 947,80, vencido há 6 dias. Posso enviar o PIX? Para não receber mais estas mensagens, responda PARAR.",
            947.80m, 6, "Primeiro contato"));
        var fernanda = Devedores[3];
        Tarefas.Add(new(Guid.NewGuid(), fernanda.Id, Hoje, fernanda.Nome, null, null,
            "Olá, Fernanda, tudo bem? Aqui é do financeiro da Clínica CDML. Consta em aberto R$ 412,30. Posso enviar o PIX? Para não receber mais estas mensagens, responda PARAR.",
            412.30m, 3, "Primeiro contato"));
        Envios.Add((carlos.Id, new(Agora.AddDays(-9), "Lembrete", CanalDeCobranca.Email, "Enviado", "sucesso", null, "entregue ao provedor")));
        Envios.Add((carlos.Id, new(Agora.AddDays(-6), "Vencimento", CanalDeCobranca.Email, "Não se sabe se chegou", "atencao", null, "o provedor não respondeu; não reenviado sozinho")));
        Envios.Add((Devedores[1].Id, new(Agora.AddDays(-36), "Primeiro contato", CanalDeCobranca.TarefaDeWhatsApp, "Feito pela equipe", "sucesso", Usuaria, null)));
        Pausas.Add((Devedores[1].Id, new(Hoje.AddDays(8), "Promessa de pagamento", Usuaria, true)));
    }
}
