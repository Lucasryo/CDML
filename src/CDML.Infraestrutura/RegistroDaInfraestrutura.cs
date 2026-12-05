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
        // v98-2, item 4: o banco avisa quando um agendamento muda (a recepção e o médico se atualizam por evento, sem reler em laço).
        servicos.AddSingleton<CDML.Aplicacao.Recepcao.AvisosDaAgenda>();
        servicos.AddSingleton<AvisoDaAgendaAoSalvar>();
        servicos.AddDbContext<BancoCdml>((sp, o) => o.UseNpgsql(conexao, BancoCdmlNoDesenho.RegistroDasMigracoes).AddInterceptors(sp.GetRequiredService<AvisoDaAgendaAoSalvar>()));
        servicos.AddSingleton<IRelogio, RelogioDaClinica>();
        // Rodada v88: o "Cadastrar" do profissional completo junta vários casos de uso numa transação só.
        servicos.AddScoped<ITransacaoDoBanco, TransacaoDoBancoEf>();
        servicos.AddPersistenciaDoFinanceiro(configuracao);
        return servicos;
    }
}
