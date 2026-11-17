using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

/// <summary>A regra do faltoso (recepção v8): uma linha só, da clínica. Tabela nova: RegraDoFaltoso (a migração sai na integração).</summary>
internal sealed class MapeamentoDaRegraDoFaltoso : IEntityTypeConfiguration<RegraDoFaltoso>
{
    public void Configure(EntityTypeBuilder<RegraDoFaltoso> b)
    {
        b.ToTable("RegraDoFaltoso");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).ValueGeneratedNever();
        b.Property(r => r.AlteradaPorNome).HasMaxLength(200).IsRequired();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}
