using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Financeiro.Cobranca;
using CDML.Aplicacao.Financeiro.Servicos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Aplicacao.Financeiro;

/// <summary>
/// Registro dos serviços do financeiro e dos cadastros. Dono: frente do motor financeiro. O
/// Program.cs só chama este método. Dependências de fora: <c>IDadosDoFinanceiro</c> e
/// <c>IArmazenamentoDeArquivos</c> (AddPersistenciaDoFinanceiro), <c>IRelogio</c>,
/// <c>IUsuarioAtual</c> (entrada), <c>ICalendarioDeDiasUteis</c>, <c>IImportadorDeExtrato</c> e
/// <c>IGeradorDePix</c> (integrações).
/// </summary>
public static class RegistroDoFinanceiro
{
    public static IServiceCollection AddFinanceiro(this IServiceCollection servicos)
    {
        servicos.AddScoped<IServicoDeContrapartes, ServicoDeContrapartes>();
        servicos.AddScoped<IServicoDeCadastrosFinanceiros, ServicoDeCadastrosFinanceiros>();
        servicos.AddScoped<Dmed.IServicoDaDmed, Dmed.ServicoDaDmed>();
        servicos.AddScoped<IServicoDeTitulos, ServicoDeTitulos>();
        servicos.AddScoped<Estoque.ServicoDeEstoque>();
        servicos.AddScoped<Estoque.IServicoDeEstoque>(s => s.GetRequiredService<Estoque.ServicoDeEstoque>());
        servicos.AddScoped<Estoque.ISaidaDeEstoque>(s => s.GetRequiredService<Estoque.ServicoDeEstoque>());
        servicos.AddScoped<Nfse.IServicoDaNfse, Nfse.ServicoDaNfse>();
        servicos.AddScoped<Particular.ServicoDePacotes>();
        servicos.AddScoped<Particular.IServicoDePacotes>(s => s.GetRequiredService<Particular.ServicoDePacotes>());
        servicos.AddScoped<Particular.IConsumoDePacote>(s => s.GetRequiredService<Particular.ServicoDePacotes>());
        servicos.AddScoped<ServicoDeMovimentos>();
        servicos.AddScoped<IServicoDeMovimentos>(s => s.GetRequiredService<ServicoDeMovimentos>());
        servicos.AddScoped<IServicoDeCaixa, ServicoDeCaixa>();
        servicos.AddScoped<IServicoDeFechamentoDeMes, ServicoDeFechamentoDeMes>();
        servicos.AddScoped<IServicoDeRecorrencias, ServicoDeRecorrencias>();
        servicos.AddScoped<IServicoDeAprovacoes, ServicoDeAprovacoes>();
        servicos.AddScoped<IServicoDeAnexos, ServicoDeAnexos>();
        servicos.AddScoped<IServicoDeConciliacao, ServicoDeConciliacao>();
        servicos.AddScoped<IServicoDeRecibos, ServicoDeRecibos>();
        servicos.AddScoped<IServicoDeConfiguracaoDoFinanceiro, ServicoDeConfiguracaoDoFinanceiro>();
        servicos.AddScoped<IServicoDoPacoteDoContador, ServicoDoPacoteDoContador>();
        // Rodada v84: importar e exportar notas fiscais (NF-e e NFS-e) ligadas às contas.
        servicos.AddScoped<Notas.IServicoDeNotasFiscais, Notas.ServicoDeNotasFiscais>();
        servicos.AddScoped<Contas.IServicoDasContasSimples, Contas.ServicoDasContasSimples>();
        servicos.AddScoped<Implantacao.IServicoDaExportacaoCompleta, Implantacao.ServicoDaExportacaoCompleta>();
        servicos.AddScoped<Implantacao.IServicoDosDadosDoPaciente, Implantacao.ServicoDosDadosDoPaciente>();
        servicos.AddScoped<IConsultasDoFinanceiro, ConsultasDoFinanceiro>();
        servicos.AddScoped<IRelatoriosDoFinanceiro, RelatoriosDoFinanceiro>();
        servicos.AddScoped<ILeiturasDoPainel, LeiturasDoPainel>();
        servicos.AddScoped<ILeiturasDoLancamento, LeiturasDoLancamento>();
        servicos.AddScoped<Particular.ILeiturasDoParticular, Particular.LeiturasDoParticular>();
        servicos.AddScoped<IServicoDeFeriadosLocais, ServicoDeFeriadosLocais>();
        servicos.AddScoped<IServicoDeRepasses, ServicoDeRepasses>();
        servicos.AddScoped<Repasses.ISessoesDePacoteParaRepasse, Particular.SessoesDePacoteParaRepasse>();

        // As portas que a régua de cobrança usa para ler o financeiro.
        servicos.AddScoped<ILeituraDeTitulosParaCobranca, LeituraDeTitulosParaCobranca>();
        servicos.AddScoped<IDadosDaClinicaParaCobranca, DadosDaClinicaParaCobrancaDoFinanceiro>();
        servicos.AddScoped<IFaixasDeAtrasoDaClinica, FaixasDeAtrasoDaClinicaDoFinanceiro>();
        servicos.AddScoped<IContaNaCorrecaoDoAtendimento, ContaNaCorrecaoDoAtendimento>();
        return servicos;
    }
}
