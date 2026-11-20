using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Telas;

/// <summary>
/// Os nomes que a pessoa lê para cada estado e o tom do selo. É vocabulário da tela, não regra:
/// QUAL é a situação vem do serviço; aqui só se diz como ela se escreve. Um lugar só, para a mesma
/// situação ter o mesmo nome em todas as telas.
/// </summary>
public static class Rotulos
{
    public static string De(SituacaoDoTitulo s) => s switch
    {
        SituacaoDoTitulo.EmAberto => "Em aberto",
        SituacaoDoTitulo.VenceHoje => "Vence hoje",
        SituacaoDoTitulo.Vencido => "Vencido",
        SituacaoDoTitulo.RecebidoEmParte => "Recebido em parte",
        SituacaoDoTitulo.Recebido => "Recebido",
        SituacaoDoTitulo.Estornado => "Estornado",
        _ => s.ToString()
    };

    public static string TipoDe(SituacaoDoTitulo s) => s switch
    {
        SituacaoDoTitulo.VenceHoje => "atencao",
        SituacaoDoTitulo.Vencido => "erro",
        SituacaoDoTitulo.RecebidoEmParte => "info",
        SituacaoDoTitulo.Recebido => "sucesso",
        _ => string.Empty
    };

    public static string De(SituacaoDaConta s) => s switch
    {
        SituacaoDaConta.EmAberto => "Em aberto",
        SituacaoDaConta.VenceHoje => "Vence hoje",
        SituacaoDaConta.Vencida => "Vencida",
        SituacaoDaConta.AguardandoAprovacao => "Aguardando aprovação",
        SituacaoDaConta.Paga => "Paga",
        SituacaoDaConta.Estornada => "Estornada",
        _ => s.ToString()
    };

    public static string TipoDe(SituacaoDaConta s) => s switch
    {
        SituacaoDaConta.VenceHoje => "atencao",
        SituacaoDaConta.Vencida => "erro",
        SituacaoDaConta.AguardandoAprovacao => "contorno",
        SituacaoDaConta.Paga => "sucesso",
        _ => string.Empty
    };

    public static string De(OrigemDoTitulo o) => o switch
    {
        OrigemDoTitulo.Particular => "Particular",
        OrigemDoTitulo.Convenio => "Convênio",
        _ => "Outras receitas"
    };

    public static string De(FormaDePagamento f) => f switch
    {
        FormaDePagamento.Pix => "Pix",
        FormaDePagamento.Dinheiro => "Dinheiro",
        FormaDePagamento.CartaoDeDebito => "Cartão de débito",
        FormaDePagamento.CartaoDeCredito => "Cartão de crédito",
        FormaDePagamento.Transferencia => "Transferência",
        _ => "Boleto"
    };

    public static readonly IReadOnlyList<Opcao> Formas = Enum.GetValues<FormaDePagamento>().Select(f => new Opcao(f.ToString(), De(f))).ToList();

    public static string De(CanalDeCobranca c) => c switch
    {
        CanalDeCobranca.Email => "E-mail",
        CanalDeCobranca.TarefaDeWhatsApp => "Tarefa de WhatsApp",
        _ => "Aviso interno"
    };

    public static string De(TipoDeMovimentoDeCaixa t) => t switch
    {
        TipoDeMovimentoDeCaixa.Abertura => "Abertura",
        TipoDeMovimentoDeCaixa.Recebimento => "Recebimento",
        TipoDeMovimentoDeCaixa.Suprimento => "Suprimento",
        TipoDeMovimentoDeCaixa.Sangria => "Sangria",
        TipoDeMovimentoDeCaixa.Pagamento => "Pagamento",
        TipoDeMovimentoDeCaixa.DiferencaDeCaixa => "Diferença de caixa",
        _ => "Fechamento"
    };
}
