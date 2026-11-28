using CDML.Aplicacao.Portas;
using CDML.Infraestrutura.Persistencia;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Infraestrutura;

public static class RegistroDaInfraestrutura
{
    /// <summary>Banco PostgreSQL pela cadeia "Clinica" (variável de ambiente ConnectionStrings__Clinica; nunca no repositório).</summary>
    public static IServiceCollection AddInfraestrutura(this IServiceCollection servicos, IConfiguration configuracao)
    {
        var conexao = configuracao.GetConnectionString("Clinica")
            ?? throw new InvalidOperationException("Falta a conexão do banco: defina ConnectionStrings__Clinica.");
        servicos.AddDbContext<BancoCdml>(o => o.UseNpgsql(conexao));
        servicos.AddSingleton<IRelogio, RelogioDaClinica>();
        // Rodada v88: o "Cadastrar" do profissional completo junta vários casos de uso numa transação só.
        servicos.AddScoped<ITransacaoDoBanco, TransacaoDoBancoEf>();
        servicos.AddPersistenciaDoFinanceiro(configuracao);
        return servicos;
    }
}
