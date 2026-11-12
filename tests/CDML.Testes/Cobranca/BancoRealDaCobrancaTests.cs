using CDML.Dominio.Cobranca;
using CDML.Infraestrutura.Persistencia;
using CDML.Infraestrutura.Persistencia.Cobranca;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static CDML.Testes.Cobranca.Fabrica;

namespace CDML.Testes.Cobranca;

/// <summary>Pulado quando CDML_TESTES_POSTGRES não está definida (o CI define).</summary>
public sealed class FactComPostgresAttribute : FactAttribute
{
    public FactComPostgresAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CDML_TESTES_POSTGRES")))
        {
            Skip = "Defina CDML_TESTES_POSTGRES para rodar contra um PostgreSQL de verdade.";
        }
    }
}

/// <summary>Um banco descartável por classe de teste, criado com EnsureCreated (nenhuma migração).</summary>
public sealed class BancoDescartavel : IAsyncLifetime
{
    private string? _admin;

    public string Conexao { get; private set; } = string.Empty;

    public BancoCdml Novo() => new(new DbContextOptionsBuilder<BancoCdml>().UseNpgsql(Conexao).Options);

    public async Task InitializeAsync()
    {
        _admin = Environment.GetEnvironmentVariable("CDML_TESTES_POSTGRES");
        if (string.IsNullOrWhiteSpace(_admin))
        {
            return;
        }

        var nome = "cdml_regua_" + Guid.NewGuid().ToString("N")[..12];
        await using (var conexao = new NpgsqlConnection(_admin))
        {
            await conexao.OpenAsync();
            await using var comando = new NpgsqlCommand($"CREATE DATABASE \"{nome}\"", conexao);
            await comando.ExecuteNonQueryAsync();
        }

        Conexao = new NpgsqlConnectionStringBuilder(_admin) { Database = nome }.ConnectionString;
        await using var banco = Novo();
        await banco.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_admin) || Conexao.Length == 0)
        {
            return;
        }

        NpgsqlConnection.ClearAllPools();
        var nome = new NpgsqlConnectionStringBuilder(Conexao).Database;
        await using var conexao = new NpgsqlConnection(_admin);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{nome}\" WITH (FORCE)", conexao);
        await comando.ExecuteNonQueryAsync();
    }
}

public class BancoRealDaCobrancaTests(BancoDescartavel banco) : IClassFixture<BancoDescartavel>
{
    [FactComPostgres]
    public async Task Rodada_completa_grava_e_le_de_volta_do_banco()
    {
        var devedor = Guid.NewGuid();
        await using var contexto = banco.Novo();
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8), new RepositorioDaCobranca(contexto));
        c.Titulos.Parcelas.Add(Parcela(D(3), 120m, devedor));   // +5: WhatsApp
        c.Titulos.Parcelas.Add(Parcela(D(11), 80m, devedor));   // −3, agrupada
        await c.LigarReguaAsync();
        c.Email.Configurado = false;

        var resumo = await c.Executor.ExecutarCicloAsync();
        resumo.EnviosCriados.Should().BeGreaterThan(0);

        await using var outro = banco.Novo();
        var repositorio = new RepositorioDaCobranca(outro);
        var regua = await repositorio.ObterReguaAsync();
        regua!.Ligada.Should().BeTrue();
        regua.Etapas.Should().HaveCount(6);
        regua.Etapas[0].Modelo.Texto.Should().Contain("{primeiro_nome}");

        var envio = (await repositorio.EnviosDoDevedorAsync(devedor)).Single();
        envio.Canal.Should().Be(CanalDeCobranca.TarefaWhatsApp);
        envio.Valor.Should().Be(200m);
        envio.Itens.Should().HaveCount(2);
        envio.LinkWhatsApp.Should().StartWith("https://wa.me/55");

        var marcas = await repositorio.MarcasDasParcelasAsync(c.Titulos.Parcelas.Select(p => p.ParcelaId).ToList());
        marcas.Should().HaveCount(2);
        (await repositorio.MensagensAoPacienteAsync(D(2), D(8))).Should().Contain(new MensagemAoPaciente(devedor, D(8)));
        (await repositorio.EtapaJaFoiUsadaAsync(regua.Etapas.Single(e => e.DiasEmRelacaoAoVencimento == 5).Id)).Should().BeTrue();
        (await repositorio.TrilhaAsync(null, 50)).Should().Contain(t => t.Acao == "Régua planejou o dia");
    }

    [FactComPostgres]
    public async Task Gravado_em_arquivo_fica_no_banco_e_o_pagamento_cancela()
    {
        var devedor = Guid.NewGuid();
        await using var contexto = banco.Novo();
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8), new RepositorioDaCobranca(contexto));
        c.Modo.EntregaDeVerdade = false;
        c.Titulos.Parcelas.Add(Parcela(D(11), 75m, devedor));
        await c.LigarReguaAsync();
        await c.Executor.ExecutarCicloAsync();

        await using (var lido = banco.Novo())
        {
            (await new RepositorioDaCobranca(lido).EnviosDoDevedorAsync(devedor)).Single().Situacao.Should().Be(SituacaoDoEnvio.GravadoEmArquivo);
        }

        c.Titulos.Pagar(c.Titulos.Parcelas[0].ParcelaId, D(8));
        await c.Executor.ExecutarCicloAsync();

        await using var depois = banco.Novo();
        (await new RepositorioDaCobranca(depois).EnviosDoDevedorAsync(devedor)).Single().Situacao.Should().Be(SituacaoDoEnvio.Cancelado);
    }

    [FactComPostgres]
    public async Task O_banco_recusa_a_mesma_etapa_para_a_mesma_parcela_duas_vezes()
    {
        var parcela = Guid.NewGuid();
        var etapa = Guid.NewGuid();

        EnvioDeCobranca Envio() => new(Guid.NewGuid(), Guid.NewGuid(), "Fictício", OrigemDoTitulo.Particular, CanalDeCobranca.AvisoInterno, etapa, "Etapa", 1, D(8),
            DateTimeOffset.UtcNow, "Teste", null, new MensagemPronta("a", "b", "c", "d"), null, null, null,
            [new ItemDoEnvio(Guid.NewGuid(), parcela, etapa, 10m, D(1), 7)]);

        await using (var primeiro = banco.Novo())
        {
            primeiro.Add(Envio());
            await primeiro.SaveChangesAsync();
        }

        await using var segundo = banco.Novo();
        segundo.Add(Envio());
        var acao = () => segundo.SaveChangesAsync();

        await acao.Should().ThrowAsync<DbUpdateException>();
    }

    [FactComPostgres]
    public async Task Email_nos_quatro_estados_fica_gravado_com_as_tentativas()
    {
        await using var contexto = banco.Novo();
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8), new RepositorioDaCobranca(contexto));
        var devedor = Guid.NewGuid();
        c.Titulos.Parcelas.Add(Parcela(D(11), 50m, devedor));
        await c.LigarReguaAsync();
        c.Email.Explodir = true;

        await c.Executor.ExecutarCicloAsync();

        await using var outro = banco.Novo();
        var envio = (await new RepositorioDaCobranca(outro).EnviosDoDevedorAsync(devedor)).Single();
        envio.Situacao.Should().Be(SituacaoDoEnvio.NaoSeSabe);
        envio.Tentativas.Should().ContainSingle().Which.Desfecho.Should().Be(DesfechoDaTentativa.NaoSeSabe);
    }

    [FactComPostgres]
    public async Task Pausas_recusas_e_consultas_rodam_no_banco()
    {
        await using var contexto = banco.Novo();
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8), new RepositorioDaCobranca(contexto));
        var devedor = Guid.NewGuid();
        c.Titulos.Parcelas.Add(Parcela(D(1), 70m, devedor));
        (await c.Acoes.RegistrarPromessaAsync(devedor, D(12), "Promete")).Ok.Should().BeTrue();
        (await c.Acoes.RegistrarRecusaDeContatoAsync(devedor, null)).Ok.Should().BeTrue();

        await using var outro = banco.Novo();
        var repositorio = new RepositorioDaCobranca(outro);
        (await repositorio.PausasEmVigorAsync(D(8))).Should().Contain(p => p.DevedorId == devedor);
        (await repositorio.PausasEmVigorAsync(D(13))).Should().Contain(p => p.DevedorId == devedor, "promessa vencida ainda não avisada continua contando");
        (await repositorio.DevedoresComRecusaAsync()).Should().Contain(devedor);

        var painel = await c.Consultas.InadimplenciaAsync();
        painel.PorDevedor.Single(d => d.DevedorId == devedor).PausadaAte.Should().Be(D(12));
        var historico = await c.Consultas.HistoricoDoDevedorAsync(devedor);
        historico.PediuParaNaoReceber.Should().BeTrue();
        historico.Pausas.Should().ContainSingle();
        (await c.Consultas.ProximosEnviosAsync()).Envios.Should().NotContain(e => e.DevedorId == devedor && e.Canal != CanalDeCobranca.AvisoInterno);
    }
}
