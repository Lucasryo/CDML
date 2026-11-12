using CDML.Aplicacao.Portas;
using CDML.Infraestrutura;
using CDML.Infraestrutura.Persistencia;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Fundacao;

public class MontagemDaAplicacaoTests
{
    [Fact]
    public void Relogio_da_clinica_usa_o_horario_de_Brasilia()
    {
        var relogio = new RelogioDaClinica();

        relogio.Agora.Offset.Should().Be(TimeSpan.FromHours(-3));
        relogio.Hoje.Should().Be(DateOnly.FromDateTime(relogio.Agora.DateTime));
    }

    [Fact]
    public void Sem_conexao_configurada_a_aplicacao_recusa_partir_com_frase_clara()
    {
        var acao = () => new ServiceCollection().AddInfraestrutura(new ConfigurationBuilder().Build());

        acao.Should().Throw<InvalidOperationException>().WithMessage("*ConnectionStrings__Clinica*");
    }

    [Fact]
    public void O_banco_monta_o_modelo_no_esquema_da_clinica()
    {
        var opcoes = new DbContextOptionsBuilder<BancoCdml>().UseNpgsql("Host=localhost;Database=modelo").Options;
        using var banco = new BancoCdml(opcoes);

        banco.Model.GetDefaultSchema().Should().Be("cdml");
    }

    [Fact]
    public void Data_com_hora_de_Brasilia_e_gravada_em_UTC_sem_mudar_o_instante()
    {
        var conversor = new DataHoraEmUtc();
        var emBrasilia = new DateTimeOffset(2026, 11, 12, 9, 30, 0, TimeSpan.FromHours(-3));

        var gravado = (DateTimeOffset)conversor.ConvertToProvider(emBrasilia)!;

        gravado.Offset.Should().Be(TimeSpan.Zero);
        gravado.Should().Be(emBrasilia);
        gravado.UtcDateTime.Hour.Should().Be(12);
    }

    [Fact]
    public void Os_quatro_estados_externos_existem_e_nada_vira_recusa_por_falta_de_rede()
    {
        Enum.GetNames<DesfechoExterno>().Should().BeEquivalentTo("Sucesso", "Recusado", "NaoSeSabe", "NaoConfigurado");
    }
}
