using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Consultorio;

// Rodada v84 (DICOM em PDF): tabelas novas ExamesDicom e ImagensDoExameDicom (migração aditiva, gerada na integração).

internal sealed class MapeamentoDoExameDicom : IEntityTypeConfiguration<ExameDicom>
{
    public void Configure(EntityTypeBuilder<ExameDicom> b)
    {
        b.ToTable("ExamesDicom");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).ValueGeneratedNever();
        b.HasOne<Contraparte>().WithMany().HasForeignKey(e => e.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(e => e.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AnexoDoPaciente>().WithMany().HasForeignKey(e => e.AnexoDoPdfId).OnDelete(DeleteBehavior.Restrict);
        b.Property(e => e.Descricao).HasMaxLength(ExameDicom.DescricaoMaxima).IsRequired();
        b.Property(e => e.Modalidade).HasMaxLength(60).IsRequired();
        b.Property(e => e.NomeNoExame).HasMaxLength(ExameDicom.NomeNoExameMaximo);
        b.Property(e => e.NumeroDoExame).HasMaxLength(64); // 28/11: coluna nova (aditiva)
        b.Property(e => e.GuardadoPorNome).HasMaxLength(200).IsRequired();
        // v118 (A8, mover e remover): colunas novas (aditivas, anuláveis), geradas na integração.
        b.Property(e => e.RemovidoPorNome).HasMaxLength(200);
        b.Property(e => e.MotivoDaRemocao).HasMaxLength(ExameDicom.MotivoMaximo);
        b.Ignore(e => e.Removido);
        b.Ignore(e => e.Imagens);
        b.HasMany<ImagemDoExameDicom>("_imagens").WithOne().HasForeignKey(i => i.ExameId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation("_imagens").UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasIndex(e => e.PacienteId);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaImagemDoExameDicom : IEntityTypeConfiguration<ImagemDoExameDicom>
{
    public void Configure(EntityTypeBuilder<ImagemDoExameDicom> b)
    {
        b.ToTable("ImagensDoExameDicom");
        b.HasKey(i => i.Id);
        b.Property(i => i.Id).ValueGeneratedNever();
        b.Property(i => i.Chave).HasMaxLength(200).IsRequired();
        b.Property(i => i.Legenda).HasMaxLength(ImagemDoExameDicom.LegendaMaxima).IsRequired();
        b.Property(i => i.Serie).HasMaxLength(ImagemDoExameDicom.LegendaMaxima); // 28/11: coluna nova (aditiva)
        b.HasIndex(i => new { i.ExameId, i.Ordem }).IsUnique();
        Convencoes.AplicarPadroes(b);
    }
}
