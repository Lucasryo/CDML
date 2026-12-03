using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Faturamento;

internal sealed class MapeamentoDoConvenioDeFaturamento : IEntityTypeConfiguration<ConvenioDeFaturamento>
{
    public void Configure(EntityTypeBuilder<ConvenioDeFaturamento> b)
    {
        b.ToTable("ConveniosDeFaturamento");
        b.HasKey(c => c.Id);
        b.Property(c => c.RegistroAns).HasMaxLength(6).IsRequired();
        // v92: os convênios que já existem são operadoras ANS (padrão true no banco). O sentinela true faz o EF gravar o false.
        b.Property(c => c.EhOperadoraAns).HasDefaultValue(true).HasSentinel(true);
        b.Property(c => c.ProcedimentosQueExigemAutorizacao).IsRequired();
        b.Property(c => c.VersaoTiss).HasMaxLength(7).IsRequired();
        b.Property(c => c.CodigoDaClinicaNaOperadora).HasMaxLength(14);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(c => c.ContraparteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Categoria>().WithMany().HasForeignKey(c => c.CategoriaDeReceitaId).OnDelete(DeleteBehavior.Restrict);

        // Um convênio de faturamento por contraparte.
        b.HasIndex(c => c.ContraparteId).IsUnique();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoPrecoDeProcedimento : IEntityTypeConfiguration<PrecoDeProcedimento>
{
    public void Configure(EntityTypeBuilder<PrecoDeProcedimento> b)
    {
        b.ToTable("PrecosDeProcedimento");
        b.HasKey(p => p.Id);
        b.Property(p => p.CodigoTuss).HasMaxLength(10).IsRequired();
        b.Property(p => p.CodigoTabela).HasMaxLength(2).IsRequired();
        b.Property(p => p.Descricao).HasMaxLength(150).IsRequired();
        b.Property(p => p.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(p => p.EncerradoPorNome).HasMaxLength(200);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(p => p.ConvenioId).OnDelete(DeleteBehavior.Restrict);

        // Um preço por procedimento e início de vigência no convênio.
        b.HasIndex(p => new { p.ConvenioId, p.CodigoTuss, p.VigenteDe }).IsUnique();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaGuia : IEntityTypeConfiguration<Guia>
{
    public void Configure(EntityTypeBuilder<Guia> b)
    {
        b.ToTable("Guias");
        b.HasKey(g => g.Id);
        b.Ignore(g => g.Profissional);
        b.Property(g => g.PacienteNome).HasMaxLength(200).IsRequired();
        b.Property(g => g.Carteirinha).HasMaxLength(20);
        b.Property(g => g.ProfissionalNome).HasMaxLength(200).IsRequired();
        b.Property(g => g.Conselho).HasMaxLength(20).IsRequired();
        b.Property(g => g.NumeroNoConselho).HasMaxLength(15).IsRequired();
        b.Property(g => g.UfDoConselho).HasMaxLength(2).IsRequired();
        b.Property(g => g.Cbo).HasMaxLength(10).IsRequired();
        b.Property(g => g.SenhaDaAutorizacao).HasMaxLength(20);
        b.Property(g => g.IndicacaoClinica).HasMaxLength(500);
        b.Property(g => g.Observacao).HasMaxLength(500);
        b.Property(g => g.NumeroNoPortal).HasMaxLength(20);
        b.Property(g => g.AvisoDePreco).HasMaxLength(300);
        b.Property(g => g.BaixadaPorNome).HasMaxLength(200);
        b.Property(g => g.MotivoDaGlosa).HasMaxLength(500);
        b.Property(g => g.MotivoDaPerda).HasMaxLength(500);
        b.Property(g => g.PerdaAprovadaPorNome).HasMaxLength(200);
        b.Property(g => g.MotivoDoCancelamento).HasMaxLength(500);
        b.Property(g => g.CriadaPorNome).HasMaxLength(200).IsRequired();
        b.OwnsMany(g => g.Itens, i =>
        {
            i.ToTable("ItensDaGuia");
            i.WithOwner().HasForeignKey("GuiaId");
            i.HasKey(x => x.Id);
            i.Property(x => x.Id).UseIdentityAlwaysColumn();
            i.Property(x => x.CodigoTuss).HasMaxLength(10).IsRequired();
            i.Property(x => x.CodigoTabela).HasMaxLength(2).IsRequired();
            i.Property(x => x.Descricao).HasMaxLength(150).IsRequired();
            i.Property(x => x.ValorUnitario).HasPrecision(14, 2);
        });
        b.Navigation(g => g.Itens).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(g => g.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(g => g.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(g => g.Numero).IsUnique();

        // O número que o portal gerou é único dentro do convênio.
        b.HasIndex(g => new { g.ConvenioId, g.NumeroNoPortal }).IsUnique().HasFilter("\"NumeroNoPortal\" IS NOT NULL").HasDatabaseName("IX_Guias_NumeroNoPortalPorConvenio");
        b.HasIndex(g => new { g.Situacao, g.Competencia });
        b.HasIndex(g => g.TituloId);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>O recurso da glosa: um por guia (o índice único segura o segundo, mesmo com dois cliques juntos).</summary>
internal sealed class MapeamentoDoRecursoDeGlosa : IEntityTypeConfiguration<RecursoDeGlosa>
{
    public void Configure(EntityTypeBuilder<RecursoDeGlosa> b)
    {
        b.ToTable("RecursosDeGlosa");
        b.HasKey(r => r.Id);
        b.Property(r => r.Justificativa).HasMaxLength(RecursoDeGlosa.MaximoDaJustificativa).IsRequired();
        b.Property(r => r.PreparadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(r => r.Protocolo).HasMaxLength(RecursoDeGlosa.MaximoDoProtocolo);
        b.Property(r => r.EnvioRegistradoPorNome).HasMaxLength(200);
        b.Property(r => r.RespostaRegistradaPorNome).HasMaxLength(200);
        b.HasOne<Guia>().WithMany().HasForeignKey(r => r.GuiaId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(r => r.GuiaId).IsUnique().HasDatabaseName("IX_RecursosDeGlosa_UmPorGuia");
        b.HasIndex(r => r.Etapa);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaCarteirinhaDoPaciente : IEntityTypeConfiguration<CarteirinhaDoPaciente>
{
    public void Configure(EntityTypeBuilder<CarteirinhaDoPaciente> b)
    {
        b.ToTable("CarteirinhasDosPacientes");
        b.HasKey(c => c.Id);
        b.Property(c => c.Numero).HasMaxLength(20).IsRequired();
        b.Property(c => c.CriadaPorNome).HasMaxLength(200).IsRequired();
        b.HasOne<Contraparte>().WithMany().HasForeignKey(c => c.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(c => c.ConvenioId).OnDelete(DeleteBehavior.Restrict);

        // A mesma carteirinha não se cadastra duas vezes para o paciente no convênio.
        b.HasIndex(c => new { c.PacienteId, c.ConvenioId, c.Numero }).IsUnique();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoProfissionalDaClinica : IEntityTypeConfiguration<ProfissionalDaClinica>
{
    public void Configure(EntityTypeBuilder<ProfissionalDaClinica> b)
    {
        b.ToTable("ProfissionaisDaClinica");
        b.HasKey(p => p.Id);
        b.Property(p => p.Nome).HasMaxLength(70).IsRequired();
        b.Property(p => p.Conselho).HasMaxLength(10).IsRequired();
        b.Property(p => p.NumeroNoConselho).HasMaxLength(15).IsRequired();
        b.Property(p => p.UfDoConselho).HasMaxLength(2).IsRequired();
        b.Property(p => p.Cbo).HasMaxLength(6).IsRequired();
        b.Property(p => p.Especialidade).HasMaxLength(100);
        b.Property(p => p.SemAcessoDeProposito).HasDefaultValue(false); // F4: aditiva; os cadastros que já existem ficam "não escolhido"
        // v107: a assinatura digitalizada (colunas novas, nulas): a chave do arquivo no armazenamento (SHA-256) e o tipo.
        b.Property(p => p.AssinaturaArquivo).HasMaxLength(64);
        b.Property(p => p.AssinaturaTipo).HasMaxLength(20);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(p => p.ContraparteId).OnDelete(DeleteBehavior.Restrict);

        // Um profissional por registro no conselho.
        b.HasIndex(p => new { p.Conselho, p.NumeroNoConselho, p.UfDoConselho }).IsUnique();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}
