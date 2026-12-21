using System.Globalization;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Previa;

/// <summary>
/// O balcão na prévia, sobre os dados fictícios da recepção: a tabela do particular, as contas do balcão, a gaveta, ontem um
/// caixa fechado às cegas com falta de R$ 10 e um pedido de estorno (para a conferência do financeiro) e, hoje, o caixa da pessoa
/// da prévia aberto às 07:50 com um recebimento. Tudo passa pelo MOTOR (ServicoDoBalcao), num relógio parado na hora de cada ato.
/// </summary>
internal static class BalcaoDaPrevia
{
    /// <summary>v92: o cartão de desconto fictício da prévia (não é operadora ANS).</summary>
    public const string CartaoSemAns = "Cartão Fictício Mais";

    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);

    public static void Semear(DadosEmMemoria d, DateOnly hoje, ICalendarioDeDiasUteis calendario, IGeradorDePix pix)
    {
        DateTimeOffset Em(DateOnly dia, int h, int m) => new(dia.ToDateTime(new TimeOnly(h, m)), Brasilia);
        var ontem = hoje.AddDays(-1);
        var autor = new Autor(null, "Camila Rocha");
        var inicio = Em(hoje.AddDays(-30), 8, 0);

        // O que o financeiro já cadastrou: plano de contas (o mínimo), formas, contas, PIX da clínica e as contas do balcão.
        var receitas = d.Por(Categoria.Criar("1", "Receitas de atendimento", NaturezaDaCategoria.Receita, null, false));
        var consultas = d.Por(Categoria.Criar("1.01", "Consultas particulares", NaturezaDaCategoria.Receita, receitas, true));
        var despesas = d.Por(Categoria.Criar("9", "Despesas financeiras", NaturezaDaCategoria.Despesa, null, false));
        d.Por(Categoria.Criar("9.04", "Diferenças de caixa", NaturezaDaCategoria.Despesa, despesas, true, PapelDaCategoria.DiferencaDeCaixa));
        // A categoria padrão do "Lançar saída" (caixa simples, 26/11/2026), a mesma do plano inicial.
        var outras = d.Por(Categoria.Criar("8", "Outras despesas", NaturezaDaCategoria.Despesa, null, false));
        var outrasDespesas = d.Por(Categoria.Criar("8.99", "Outras despesas", NaturezaDaCategoria.Despesa, outras, true));
        foreach (var (nome, tipo) in new[] { ("Dinheiro", TipoDeFormaDePagamento.Dinheiro), ("Pix", TipoDeFormaDePagamento.Pix),
                     ("Cartão de débito", TipoDeFormaDePagamento.CartaoDeDebito), ("Cartão de crédito", TipoDeFormaDePagamento.CartaoDeCredito) })
        {
            d.Por(FormaDePagamento.Criar(nome, tipo));
        }

        var gaveta = d.Por(ContaFinanceira.Criar("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 150m, hoje.AddDays(-30), inicio));
        var banco = d.Por(ContaFinanceira.Criar("Banco Pioneiro · conta movimento", TipoDeContaFinanceira.Banco, 12000m, hoje.AddDays(-30), inicio));
        var cartoes = d.Por(ContaFinanceira.Criar("Recebíveis de cartão", TipoDeContaFinanceira.Banco, 0m, hoje.AddDays(-30), inicio));
        var config = ConfiguracaoDoFinanceiro.Padrao();
        // B13: a mesma clínica fictícia dos documentos da prévia (ConsultorioDaPrevia), para o comprovante e a receita não dizerem
        // clínicas diferentes. No sistema real os dois leem a ConfiguracaoDoFinanceiro, preenchida na instalação.
        config.DefinirRecebedor("financeiro@clinica.exemplo", "CENTRO MEDICO LAGOMAR", "CIDADE EXEMPLO", null, "Rua das Acácias, 120 · Centro");
        config.DefinirClinica("Centro Médico Lagomar (prévia)", "Centro Médico Lagomar (prévia) Serviços Médicos Ltda.", null);
        d.Por(config);
        var balcao = ConfiguracaoDoBalcao.Padrao();
        balcao.Definir(banco.Id, cartoes.Id, consultas.Id, autor, inicio);
        d.Por(balcao);

        var livia = d.Ler<ProfissionalDaClinica>().Single(p => p.Nome == "Dra. Lívia Moraes");
        d.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 280m, hoje.AddDays(-30), autor, inicio));
        d.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, livia.Id, "Consulta em consultório (clínica geral)", 350m, hoje.AddDays(-30), autor, inicio));
        d.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Retorno, null, null, "Retorno em até 30 dias", 150m, hoje.AddDays(-30), autor, inicio));
        var antigo = d.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Retorno, null, null, "Retorno em até 30 dias", 120m, hoje.AddDays(-400), autor, inicio));
        antigo.EncerrarAntesDe(hoje.AddDays(-30), autor, inicio);

        // v91 (dono): procedimentos e sessões (tipo de atendimento de natureza Sessão) com preço por sessão, e um convênio com preço por
        // especialidade e por exame (como o BRASEG). Nomes e valores fictícios.
        var infiltracao = d.Por(TipoDeAtendimentoDaAgenda.Criar("Infiltração", TipoDeAgendamento.Sessao, 30, "Dermatologia", null, null, autor, inicio));
        d.Por(TipoDeAtendimentoDaAgenda.Criar("Peeling químico", TipoDeAgendamento.Sessao, 40, "Dermatologia", null, null, autor, inicio));
        d.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Sessao, null, null, "Infiltração", 240m, hoje.AddDays(-30), autor, inicio, null, infiltracao.Id));
        // v95 (QA do Design): os exemplos do contrato, para a busca do Agendar e de Serviços e preços achar "DIU" e "USG". Valores fictícios.
        var diu = d.Por(TipoDeAtendimentoDaAgenda.Criar("Colocação de DIU", TipoDeAgendamento.Sessao, 40, null, null, null, autor, inicio));
        d.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Sessao, null, null, "Colocação de DIU", 410m, hoje.AddDays(-30), autor, inicio, null, diu.Id));
        var usgMama = d.Por(TipoDeAtendimentoDaAgenda.Criar("USG mama", TipoDeAgendamento.Exame, 20, null, null, null, autor, inicio));
        d.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Exame, null, null, "USG mama", 170m, hoje.AddDays(-30), autor, inicio, null, usgMama.Id));
        if (d.Ler<ConvenioDeFaturamento>().OrderBy(c => c.RegistroAns).FirstOrDefault() is { } convenio)
        {
            d.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, "Consulta (convênio)", 190m, hoje.AddDays(-30), autor, inicio, null, null, convenio.Id));
            d.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, "Consulta de clínica geral (convênio)", 158m, hoje.AddDays(-30), autor, inicio,
                livia.Especialidade, null, convenio.Id));
            d.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Sessao, null, null, "Infiltração (convênio)", 206m, hoje.AddDays(-30), autor, inicio, null, infiltracao.Id, convenio.Id));
        }

        // v92 (dono): um cartão de desconto que NÃO é operadora ANS. Sem guia: o atendimento é particular, pela tabela dele.
        if (d.Ler<ConvenioDeFaturamento>().FirstOrDefault() is { } outro)
        {
            var cadastro = d.Por(Contraparte.Criar(TipoDeContraparte.Convenio, CartaoSemAns, null, inicio));
            var cartao = d.Por(ConvenioDeFaturamento.Criar(cadastro.Id, string.Empty, 30, 30, ExigenciaDeAutorizacao.Nunca, null, outro.CategoriaDeReceitaId, inicio, ehOperadoraAns: false));
            d.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, "Consulta (cartão)", 173m, hoje.AddDays(-30), autor, inicio, null, null, cartao.Id));
            d.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Sessao, null, null, "Infiltração (cartão)", 211m, hoje.AddDays(-30), autor, inicio, null, infiltracao.Id, cartao.Id));
        }

        // Ontem: a Joana (outra recepcionista) recebeu e pediu um estorno. Caixa simples (dono, 26/11/2026): ninguém abre nem fecha
        // caixa; o dinheiro entra na sessão interna do dia, e o dia de ontem fecha sozinho no primeiro recebimento de hoje.
        var joana = new SemeadorDaPrevia(Guid.NewGuid(), "Joana Matos");
        var irene = d.Ler<Contraparte>().Single(c => c.Nome == "Irene Castro Lobo").Id;
        var deOntem = d.Por(Agendamento.Marcar(irene, livia.Id, ontem, new TimeOnly(9, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, autor, Em(ontem.AddDays(-7), 10, 0)));
        deOntem.RegistrarChegada(ontem, autor, Em(ontem, 8, 52));
        deOntem.MarcarAtendido(autor, Em(ontem, 9, 34));
        var deIrene = Exigir(Servico(d, joana, Em(ontem, 9, 40), calendario, pix).ReceberAsync(new PagamentoNoBalcao(deOntem.Id, null, 0m, null,
            [new ParteInformada(FormaNoBalcao.Dinheiro, 350m, Entregue: 400m)], false, Guid.NewGuid())));
        Exigir(Servico(d, joana, Em(ontem, 16, 10), calendario, pix).PedirEstornoAsync(deIrene.RecebimentoId,
            "A paciente já tinha pago por PIX no agendamento: cobrado em dobro."));

        // Hoje: um recebimento da pessoa da prévia (o mesmo id de quem entra, em qualquer "ver como").
        var eu = new SemeadorDaPrevia(UsuarioDaPrevia.IdFixo, "Camila Rocha");
        var otavio = d.Ler<Contraparte>().Single(c => c.Nome == "Otávio Rezende Lima").Id;
        var retorno = d.Ler<Agendamento>().Single(a => a.PacienteId == otavio && a.Data == hoje);
        Exigir(Servico(d, eu, Em(hoje, 8, 35), calendario, pix).ReceberAsync(new PagamentoNoBalcao(retorno.Id, null, 0m, null,
            [new ParteInformada(FormaNoBalcao.Dinheiro, 150m, Entregue: 200m)], false, Guid.NewGuid())));

        // Hoje: uma saída fixa (caixa simples), para a tela Entradas e saídas e o RDO terem o que conferir.
        Exigir(Servico(d, eu, Em(hoje, 9, 10), calendario, pix).LancarSaidaAsync(new SaidaInformada(25m, FormaNoBalcao.Dinheiro, "Compra de material de limpeza",
            outrasDespesas.Id, Guid.NewGuid())));

        SemearContasSimples(d, hoje, autor, banco.Id, outrasDespesas.Id, consultas.Id, Em(hoje, 8, 0));
    }

    /// <summary>
    /// Rodada v84: as contas a pagar e a receber da prévia, relativas ao dia (a vencer, vencidas e pagas) e uma nota já
    /// importada (a da chave de NotasDeExemplo: reimportar o mesmo XML mostra "Já importada"). Tudo fictício.
    /// v123 (R3-11): cada aba com o seu valor, para a demonstração não mostrar o mesmo total nas três.
    /// </summary>
    private static void SemearContasSimples(DadosEmMemoria d, DateOnly hoje, Autor autor, Guid banco, Guid despesa, Guid receita, DateTimeOffset agora)
    {
        string[] fornecedores = ["Distribuidora Fictícia de Materiais Ltda", "Laboratório Fictício de Análises", "Energia Fictícia S.A.", "Limpeza Fictícia ME",
            "Aluguel Fictício Imóveis", "Internet Fictícia Telecom"];
        var pagadores = d.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente).OrderBy(c => c.Nome).Take(6).Select(c => c.Id).ToList();
        var pix = d.Ler<FormaDePagamento>().First(f => f.Tipo == TipoDeFormaDePagamento.Pix).Id;
        var fornecedorIds = fornecedores.Select(n => d.Por(Contraparte.Criar(TipoDeContraparte.Fornecedor, n, null, agora)).Id).ToList();
        Titulo? primeiraCompra = null;
        for (var i = 0; i < 6; i++)
        {
            foreach (var (natureza, quem, categoria, nome) in new[]
                     {
                         (NaturezaDoTitulo.Pagar, fornecedorIds[i], despesa, fornecedores[i]),
                         (NaturezaDoTitulo.Receber, pagadores.Count > 0 ? pagadores[i % pagadores.Count] : fornecedorIds[i], receita, "Consulta particular"),
                     })
            {
                // A vencer (daqui a 2 a 12 dias), vencida (2 a 12 dias atrás) e paga (vencida e paga ontem), cada uma com o seu valor.
                foreach (var (dias, paga, valor) in new[] { (2 + (i * 2), false, 90m + (i * 47.5m)), (-(2 + (i * 2)), false, 70m + (i * 32.5m)), (-(3 + i), true, 120m + (i * 55m)) })
                {
                    var venc = hoje.AddDays(dias);
                    var t = d.Por(Titulo.Criar(natureza, quem, natureza == NaturezaDoTitulo.Pagar ? $"{nome} · fatura" : nome, (1000 + (i * 10) + dias).ToString(CultureInfo.InvariantCulture),
                        categoria, new DateOnly(venc.Year, venc.Month, 1), [new ParcelaPlanejada(valor, venc, venc)], null, null, OrigemDoTitulo.Manual, autor, agora));
                    if (paga)
                    {
                        d.Por(t.Baixar(new DadosDaBaixa(t.Parcelas[0].Id, banco, hoje.AddDays(-1), valor, 0m, 0m, 0m, pix, null, null, null, null), null, autor, agora));

                        // v116: parte das contas recebidas teve devolução de parte (o "Devolver parte" do balcão): a linha segue sendo o recebimento.
                        if (natureza == NaturezaDoTitulo.Receber && i % 2 == 0)
                        {
                            var (devolucao, ajuste) = t.DevolverParteDaBaixa(banco, 10m, pix, hoje.AddDays(-1), t.Competencia, null, "Devolução parcial", null, "Valor combinado era menor", autor, agora.AddMinutes(1));
                            d.Por(devolucao);
                            d.Por(ajuste);
                        }
                    }

                    if (natureza == NaturezaDoTitulo.Pagar && !paga && dias > 0) primeiraCompra ??= t;
                }
            }
        }

        if (primeiraCompra is { } compra)
        {
            var nota = d.Por(NotaFiscalImportada.Registrar(TipoDaNotaImportada.NFe, DirecaoDaNotaImportada.Compra, ChaveDaNotaJaImportada, "123", "1", hoje.AddDays(-5), compra.Parcelas[0].Valor,
                CnpjDoFornecedorDeExemplo, fornecedores[0], null, null, compra.Id, autor, agora));

            // A nota veio com o XML (rodada v86: sem ele, ela seria "só do PDF" e o XML a completaria em vez de dizer "Já importada").
            var xml = System.Text.Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"UTF-8\"?><nfeProc xmlns=\"http://www.portalfiscal.inf.br/nfe\"><NFe><infNFe Id=\"NFe{ChaveDaNotaJaImportada}\"><ide><mod>55</mod><serie>1</serie><nNF>123</nNF></ide><emit><CNPJ>{CnpjDoFornecedorDeExemplo}</CNPJ><xNome>{fornecedores[0]}</xNome></emit></infNFe></NFe></nfeProc>");
            var guardado = RecepcaoDaPrevia.GuardarArquivoSemeado(xml, "nfe-123.xml", "application/xml");
            var anexo = d.Por(Anexo.Novo(DonoDoAnexo.Titulo, compra.Id, guardado.Chave, guardado.NomeOriginal, guardado.TipoDeConteudo, guardado.Tamanho, guardado.Sha256, autor, agora));
            nota.Anexar(anexo.Id, null);
        }
    }

    /// <summary>A chave da NF-e de exemplo (fictícia) já importada na prévia: a mesma do XML em Shared/CDML/rodada-v84/notas-de-exemplo.</summary>
    public const string ChaveDaNotaJaImportada = "35261144555666000181550010000001231000000010";

    public const string CnpjDoFornecedorDeExemplo = "44555666000181";

    private static ServicoDoBalcao Servico(DadosEmMemoria d, IUsuarioAtual quem, DateTimeOffset agora, ICalendarioDeDiasUteis calendario, IGeradorDePix pix) =>
        new(d, quem, new RelogioParado(agora), calendario, pix);

    private static void Exigir(Task<Resultado> tarefa)
    {
        var r = tarefa.GetAwaiter().GetResult();
        if (!r.Sucesso) throw new InvalidOperationException("Semente do balcão da prévia: " + r.Mensagem);
    }

    private static T Exigir<T>(Task<Resultado<T>> tarefa)
    {
        var r = tarefa.GetAwaiter().GetResult();
        return r.Sucesso ? r.Valor! : throw new InvalidOperationException("Semente do balcão da prévia: " + r.Mensagem);
    }

    /// <summary>Quem semeia: uma pessoa fictícia com todas as permissões (só na semente).</summary>
    private sealed class SemeadorDaPrevia(Guid id, string nome) : IUsuarioAtual
    {
        public Guid? Id => id;
        public string Nome => nome;
        public bool Pode(string permissao) => true;
    }

    private sealed class RelogioParado(DateTimeOffset agora) : IRelogio
    {
        public DateTimeOffset Agora => agora;
        public DateOnly Hoje => DateOnly.FromDateTime(agora.DateTime);
    }
}
