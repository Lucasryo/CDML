using CDML.Dominio.Crm;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Crm;

/// <summary>Os modelos (templates) do WhatsApp do CRM. O nome é único: é o mesmo da Meta.</summary>
internal sealed class MapeamentoDoModeloDoCrm : IEntityTypeConfiguration<ModeloDoCrm>
{
    public void Configure(EntityTypeBuilder<ModeloDoCrm> b)
    {
        b.ToTable("ModelosDoCrm");
        b.HasKey(m => m.Id);
        b.Property(m => m.Nome).HasMaxLength(ModeloDoCrm.NomeMaximo).IsRequired();
        b.Property(m => m.Idioma).HasMaxLength(10).IsRequired();
        b.Property(m => m.Categoria).HasConversion<int>();
        b.Property(m => m.Finalidade).HasConversion<int>();
        b.Property(m => m.Corpo).HasMaxLength(ModeloDoCrm.CorpoMaximo).IsRequired();
        b.Property(m => m.Botoes).HasMaxLength(ModeloDoCrm.BotoesMaximo);
        b.Property(m => m.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Ignore(m => m.Variaveis);
        b.Ignore(m => m.ListaDeBotoes);
        b.HasIndex(m => m.Nome).IsUnique().HasDatabaseName("IX_ModelosDoCrm_Nome");
        Convencoes.AplicarPadroes(b);
        Convencoes.Versionar(b);
    }
}

/// <summary>
/// A fila de saída do CRM. A chave de idempotência é única no banco: dois pedidos com a mesma chave, mesmo ao mesmo tempo, viram
/// um envio só. O IdNaMeta é indexado para o webhook achar o envio pelo status e pela resposta.
/// </summary>
internal sealed class MapeamentoDoEnvioDoCrm : IEntityTypeConfiguration<EnvioDoCrm>
{
    public void Configure(EntityTypeBuilder<EnvioDoCrm> b)
    {
        b.ToTable("EnviosDoCrm");
        b.HasKey(e => e.Id);
        b.Property(e => e.ChaveDeIdempotencia).HasMaxLength(EnvioDoCrm.ChaveMaxima).IsRequired();
        b.Property(e => e.Modelo).HasMaxLength(ModeloDoCrm.NomeMaximo).IsRequired();
        b.Property(e => e.Idioma).HasMaxLength(10).IsRequired();
        b.Property(e => e.Para).HasMaxLength(20).IsRequired();
        b.Property(e => e.VariaveisJson).HasMaxLength(4000).IsRequired();
        b.Property(e => e.Texto).HasMaxLength(2000).IsRequired();
        b.Property(e => e.Situacao).HasConversion<int>();
        b.Property(e => e.Intencao).HasConversion<int?>();
        b.Property(e => e.IdNaMeta).HasMaxLength(200);
        b.Property(e => e.Motivo).HasMaxLength(EnvioDoCrm.MotivoMaximo);
        b.Property(e => e.TextoDaResposta).HasMaxLength(EnvioDoCrm.MotivoMaximo);
        b.Property(e => e.EnfileiradoPorNome).HasMaxLength(200).IsRequired();
        b.Ignore(e => e.ParaMascarado);
        b.HasIndex(e => e.ChaveDeIdempotencia).IsUnique().HasDatabaseName("IX_EnviosDoCrm_ChaveDeIdempotencia");
        b.HasIndex(e => e.IdNaMeta).HasDatabaseName("IX_EnviosDoCrm_IdNaMeta");
        b.HasIndex(e => e.AgendamentoId).HasDatabaseName("IX_EnviosDoCrm_AgendamentoId");
        b.HasIndex(e => e.EnfileiradoEm).HasDatabaseName("IX_EnviosDoCrm_EnfileiradoEm");
        Convencoes.AplicarPadroes(b);
        Convencoes.Versionar(b);
    }
}
