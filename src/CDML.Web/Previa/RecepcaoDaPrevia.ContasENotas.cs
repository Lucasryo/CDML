using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Financeiro.Notas;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>Rodada v84 na prévia: as contas simples e as notas fiscais no motor de verdade, sobre os mesmos dados fictícios (semente em BalcaoDaPrevia).</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IContasSimplesNaTela ContasSimples(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ContasSimplesSobreOMotor(new ServicoDasContasSimples(dados, usuario, relogio, new ServicoDeTitulos(dados, usuario, relogio, _calendario),
            new ServicoDeMovimentos(dados, usuario, relogio, _calendario)));
    }

    /// <summary>O recibo formal das contas simples sobre os mesmos dados delas (o motor de produção, não a lista antiga da prévia).</summary>
    public IReciboDaConta ReciboDaConta(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ContasAReceberSobreOMotor(new ConsultasDoFinanceiro(dados, usuario, relogio), new ServicoDeMovimentos(dados, usuario, relogio, _calendario),
            new ServicoDeTitulos(dados, usuario, relogio, _calendario), new ServicoDeRecibos(dados, usuario, relogio, Pix(sp)),
            new CDML.Aplicacao.Cadastros.ServicoDeCadastrosFinanceiros(dados, usuario, relogio), relogio, new LeiturasDoPainel(dados, usuario, relogio, _calendario));
    }

    public INotasFiscaisNaTela NotasFiscais(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new NotasFiscaisSobreOMotor(new ServicoDeNotasFiscais(dados, usuario, relogio, ArquivosEmMemoria),
            new ServicoDeAnexos(dados, usuario, relogio, ArquivosEmMemoria));
    }
}
