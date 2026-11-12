using CDML.Dominio.Cobranca;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CDML.Infraestrutura.Persistencia.Cobranca;

// Tabelas da régua de cobrança. Prefixo "cobranca_" no esquema da clínica; enums gravados como texto
// (legíveis numa consulta direta e estáveis se a ordem do enum mudar). Migração: só quem integra gera.

/// <summary>
/// O PostgreSQL (timestamptz, via Npgsql) só aceita horário em UTC, e o relógio da clínica entrega
/// horário de Brasília (−03:00). Grava em UTC e devolve no horário de Brasília, para a tela mostrar
/// a hora da clínica sem conversão.
/// </summary>
internal static class HorarioNoBanco
{
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private static readonly ValueConverter<DateTimeOffset, DateTimeOffset> Conversor = new(
        v => v.ToUniversalTime(),
        v => TimeZoneInfo.ConvertTime(v, Fuso));

    private static readonly ValueConverter<DateTimeOffset?, DateTimeOffset?> ConversorOpcional = new(
        v => v.HasValue ? v.Value.ToUniversalTime() : v,
        v => v.HasValue ? TimeZoneInfo.ConvertTime(v.Value, Fuso) : v);

    public static void Aplicar<T>(EntityTypeBuilder<T> b)
        where T : class
    {
        foreach (var propriedade in b.Metadata.ClrType.GetProperties())
        {
            if (propriedade.PropertyType == typeof(DateTimeOffset))
            {
                b.Property(propriedade.Name).HasConversion(Conversor);
            }
            else if (propriedade.PropertyType == typeof(DateTimeOffset?))
            {
                b.Property(propriedade.Name).HasConversion(ConversorOpcional);
            }
        }
    }
}

internal sealed class MapeamentoDaRegua : IEntityTypeConfiguration<Regua>
{
    public void Configure(EntityTypeBuilder<Regua> b)
    {
        b.ToTable("cobranca_regua");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).ValueGeneratedNever();
        b.Property(r => r.Nome).HasMaxLength(120).IsRequired();
        b.Ignore(r => r.Etapas);
        b.Ignore(r => r.MaiorAntecedenciaEmDias);
        b.HasMany<EtapaDaRegua>("_etapas").WithOne().HasForeignKey(e => e.ReguaId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation("_etapas").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class MapeamentoDaEtapa : IEntityTypeConfiguration<EtapaDaRegua>
{
    public void Configure(EntityTypeBuilder<EtapaDaRegua> b)
    {
        b.ToTable("cobranca_etapa");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).ValueGeneratedNever();
        b.Property(e => e.Nome).HasMaxLength(80).IsRequired();
        b.Property(e => e.Canal).HasConversion<string>().HasMaxLength(20);
        b.Ignore(e => e.Quando);
        b.HasIndex(e => new { e.ReguaId, e.DiasEmRelacaoAoVencimento }).IsUnique();
        b.OwnsOne(e => e.Modelo, m =>
        {
            m.Property(x => x.Assunto).HasColumnName("ModeloAssunto").HasMaxLength(ModeloDeMensagem.LimiteDoAssunto).IsRequired();
            m.Property(x => x.Texto).HasColumnName("ModeloTexto").HasMaxLength(ModeloDeMensagem.LimiteDoTexto).IsRequired();
            m.Property(x => x.Html).HasColumnName("ModeloHtml");
            m.Property(x => x.TextoCurto).HasColumnName("ModeloTextoCurto").HasMaxLength(ModeloDeMensagem.LimiteDoTextoCurto).IsRequired();
        });
        b.Navigation(e => e.Modelo).IsRequired();
    }
}

internal sealed class MapeamentoDoEnvio : IEntityTypeConfiguration<EnvioDeCobranca>
{
    public void Configure(EntityTypeBuilder<EnvioDeCobranca> b)
    {
        b.ToTable("cobranca_envio");
        HorarioNoBanco.Aplicar(b);
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).ValueGeneratedNever();
        b.Property(e => e.NomeDoDevedor).HasMaxLength(200).IsRequired();
        b.Property(e => e.Origem).HasConversion<string>().HasMaxLength(20);
        b.Property(e => e.Canal).HasConversion<string>().HasMaxLength(20);
        b.Property(e => e.Situacao).HasConversion<string>().HasMaxLength(30);
        b.Property(e => e.NomeDaEtapa).HasMaxLength(80).IsRequired();
        b.Property(e => e.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(e => e.Destino).HasMaxLength(320);
        b.Property(e => e.Assunto).HasMaxLength(300).IsRequired();
        b.Property(e => e.Texto).IsRequired();
        b.Property(e => e.Html).IsRequired();
        b.Property(e => e.TextoCurto).IsRequired();
        b.Property(e => e.Valor).HasPrecision(14, 2);
        b.Property(e => e.ChaveDeIdempotencia).HasMaxLength(100).IsRequired();
        b.Property(e => e.ConcluidoPorNome).HasMaxLength(200);
        b.Property(e => e.Observacao).HasMaxLength(1000);
        b.Ignore(e => e.Itens);
        b.Ignore(e => e.Tentativas);
        b.Ignore(e => e.FalaComOPaciente);
        b.Ignore(e => e.EmAberto);
        b.HasMany<ItemDoEnvio>("_itens").WithOne().HasForeignKey(i => i.EnvioId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany<TentativaDeEnvio>("_tentativas").WithOne().HasForeignKey(t => t.EnvioId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation("_itens").UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Navigation("_tentativas").UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasIndex(e => new { e.Situacao, e.Canal });
        b.HasIndex(e => e.DevedorId);
        b.HasIndex(e => new { e.DiaDeReferencia, e.DevedorId });
    }
}

internal sealed class MapeamentoDoItemDoEnvio : IEntityTypeConfiguration<ItemDoEnvio>
{
    public void Configure(EntityTypeBuilder<ItemDoEnvio> b)
    {
        b.ToTable("cobranca_envio_item");
        b.HasKey(i => i.Id);
        b.Property(i => i.Id).ValueGeneratedNever();
        b.Property(i => i.Valor).HasPrecision(14, 2);

        // A idempotência no banco: a mesma etapa para a mesma parcela, uma vez só, mesmo com duas
        // instâncias rodando ao mesmo tempo (produção e reserva por engano).
        b.HasIndex(i => new { i.ParcelaId, i.EtapaId }).IsUnique().HasFilter("\"EtapaId\" IS NOT NULL");
    }
}

internal sealed class MapeamentoDaTentativa : IEntityTypeConfiguration<TentativaDeEnvio>
{
    public void Configure(EntityTypeBuilder<TentativaDeEnvio> b)
    {
        b.ToTable("cobranca_envio_tentativa");
        HorarioNoBanco.Aplicar(b);
        b.HasKey(t => t.Id);
        b.Property(t => t.Id).ValueGeneratedNever();
        b.Property(t => t.Desfecho).HasConversion<string>().HasMaxLength(20);
        b.Property(t => t.IdentificadorNoProvedor).HasMaxLength(200);
        b.Property(t => t.Mensagem).HasMaxLength(1000);
    }
}

internal sealed class MapeamentoDaPausa : IEntityTypeConfiguration<PausaDaCobranca>
{
    public void Configure(EntityTypeBuilder<PausaDaCobranca> b)
    {
        b.ToTable("cobranca_pausa");
        HorarioNoBanco.Aplicar(b);
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.Motivo).HasConversion<string>().HasMaxLength(30);
        b.Property(p => p.Observacao).HasMaxLength(1000);
        b.Property(p => p.RegistradaPorNome).HasMaxLength(200).IsRequired();
        b.Property(p => p.EncerradaPorNome).HasMaxLength(200);
        b.HasIndex(p => p.DevedorId);
    }
}

internal sealed class MapeamentoDaRecusa : IEntityTypeConfiguration<RecusaDeContato>
{
    public void Configure(EntityTypeBuilder<RecusaDeContato> b)
    {
        b.ToTable("cobranca_recusa_de_contato");
        HorarioNoBanco.Aplicar(b);
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).ValueGeneratedNever();
        b.Property(r => r.Observacao).HasMaxLength(1000);
        b.Property(r => r.RegistradaPorNome).HasMaxLength(200).IsRequired();
        b.Property(r => r.RetiradaPorNome).HasMaxLength(200);
        b.Ignore(r => r.Ativa);
        b.HasIndex(r => r.DevedorId);
    }
}

internal sealed class MapeamentoDaTrilha : IEntityTypeConfiguration<RegistroDaTrilhaDeCobranca>
{
    public void Configure(EntityTypeBuilder<RegistroDaTrilhaDeCobranca> b)
    {
        b.ToTable("cobranca_trilha");
        HorarioNoBanco.Aplicar(b);
        b.HasKey(t => t.Id);
        b.Property(t => t.Id).ValueGeneratedNever();
        b.Property(t => t.UsuarioNome).HasMaxLength(200).IsRequired();
        b.Property(t => t.Acao).HasMaxLength(120).IsRequired();
        b.Property(t => t.Detalhe).HasMaxLength(2000).IsRequired();
        b.HasIndex(t => t.Em);
        b.HasIndex(t => t.AlvoId);
    }
}
