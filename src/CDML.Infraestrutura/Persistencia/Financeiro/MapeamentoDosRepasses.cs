using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

internal sealed class MapeamentoDaRegraDeRepasse : IEntityTypeConfiguration<RegraDeRepasse>
{
    public void Configure(EntityTypeBuilder<RegraDeRepasse> b)
    {
        b.ToTable("RegrasDeRepasse");
        b.HasKey(r => r.Id);
        b.Ignore(r => r.Especificidade);
        b.Property(r => r.CodigoDoProcedimento).HasMaxLength(10);
        b.Property(r => r.DescricaoDoProcedimento).HasMaxLength(150);
        b.Property(r => r.CriadaPorNome).HasMaxLength(200).IsRequired();
        b.Property(r => r.EncerradaPorNome).HasMaxLength(200);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(r => r.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(r => r.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(r => new { r.ProfissionalId, r.VigenteDe });
        // Regras de antes desta mudança eram só de convênio: na migração da integração, as linhas existentes ganham
        // Origem = 2 (Convênio) e CalculoDoParticular = 1 (Líquido) no UPDATE; nada de valor padrão no banco (0 = Todas é válido).
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoFechamentoDeRepasse : IEntityTypeConfiguration<FechamentoDeRepasse>
{
    /// <summary>
    /// Um fechamento do MÊS por profissional e competência: o segundo envio (duplo clique, duas pessoas) é recusado no banco. O
    /// fechamento do dia (item 18) fica fora deste índice: o mesmo dia pode ter mais de um (o segundo leva só o que entrou depois), e
    /// o mesmo atendimento duas vezes é recusado pelo índice da chave de origem dos itens.
    /// </summary>
    public const string IndiceUmPorProfissionalEMes = "IX_FechamentosDeRepasse_UmPorProfissionalEMes";

    public void Configure(EntityTypeBuilder<FechamentoDeRepasse> b)
    {
        b.ToTable("FechamentosDeRepasse");
        b.HasKey(f => f.Id);
        b.Property(f => f.FechadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(f => f.EstornadoPorNome).HasMaxLength(200);
        b.Property(f => f.MotivoDoEstorno).HasMaxLength(500);
        b.Ignore(f => f.Vigente);
        b.Ignore(f => f.EhDoDia);
        b.HasMany(f => f.Itens).WithOne().HasForeignKey(i => i.FechamentoId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(f => f.Itens).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        b.HasMany(f => f.Producao).WithOne().HasForeignKey(i => i.FechamentoId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(f => f.Producao).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(f => f.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(f => f.ContraparteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Titulo>().WithMany().HasForeignKey(f => f.TituloId).OnDelete(DeleteBehavior.Restrict);
        // Só entre os que valem e só no mês: o estornado fica guardado e não impede fechar a competência de novo; o do dia não conta.
        b.HasIndex(f => new { f.ProfissionalId, f.Ano, f.Mes }).IsUnique().HasFilter("\"EstornadoEm\" IS NULL AND \"Dia\" IS NULL").HasDatabaseName(IndiceUmPorProfissionalEMes);
        b.HasIndex(f => new { f.Ano, f.Mes });
        b.HasIndex(f => new { f.ProfissionalId, f.Dia });
        b.HasIndex(f => f.TituloId);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoItemDoFechamentoDeRepasse : IEntityTypeConfiguration<ItemDoFechamentoDeRepasse>
{
    /// <summary>O mesmo procedimento de uma guia não entra em dois fechamentos: nada se repassa duas vezes.</summary>
    public const string IndiceGuiaUmaVez = "IX_ItensDoFechamentoDeRepasse_GuiaUmaVez";

    public void Configure(EntityTypeBuilder<ItemDoFechamentoDeRepasse> b)
    {
        b.ToTable("ItensDoFechamentoDeRepasse");
        b.HasKey(i => i.Id);
        b.Property(i => i.CodigoDoProcedimento).HasMaxLength(10).IsRequired();
        b.Property(i => i.DescricaoDoProcedimento).HasMaxLength(150).IsRequired();
        b.HasOne<Guia>().WithMany().HasForeignKey(i => i.GuiaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<RegraDeRepasse>().WithMany().HasForeignKey(i => i.RegraId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(i => i.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(i => new { i.GuiaId, i.ItemDaGuiaId }).IsUnique().HasFilter("\"EstornadoEm\" IS NULL").HasDatabaseName(IndiceGuiaUmaVez);
        b.HasIndex(i => i.FechamentoId);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoItemDaProducaoNoFechamento : IEntityTypeConfiguration<ItemDaProducaoNoFechamento>
{
    /// <summary>A mesma origem (recebimento e item, sessão, abatimento, ajuste) não entra em dois fechamentos que valem.</summary>
    public const string IndiceOrigemUmaVez = "IX_ItensDaProducaoNoFechamento_OrigemUmaVez";

    public void Configure(EntityTypeBuilder<ItemDaProducaoNoFechamento> b)
    {
        b.ToTable("ItensDaProducaoNoFechamento");
        b.HasKey(i => i.Id);
        b.Property(i => i.ChaveDeOrigem).HasMaxLength(120).IsRequired();
        b.Property(i => i.Descricao).HasMaxLength(150).IsRequired();
        b.Property(i => i.Detalhe).HasMaxLength(300).IsRequired();
        b.Property(i => i.Regra).HasMaxLength(120).IsRequired();
        b.HasOne<RegraDeRepasse>().WithMany().HasForeignKey(i => i.RegraId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(i => i.ChaveDeOrigem).IsUnique().HasFilter("\"EstornadoEm\" IS NULL").HasDatabaseName(IndiceOrigemUmaVez);
        b.HasIndex(i => i.FechamentoId);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoAjusteDeRepasse : IEntityTypeConfiguration<AjusteDeRepasse>
{
    public void Configure(EntityTypeBuilder<AjusteDeRepasse> b)
    {
        b.ToTable("AjustesDeRepasse");
        b.HasKey(a => a.Id);
        b.Ignore(a => a.Vigente);
        b.Ignore(a => a.ChaveDeOrigem);
        b.Property(a => a.Motivo).HasMaxLength(300).IsRequired();
        b.Property(a => a.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(a => a.CanceladoPorNome).HasMaxLength(200);
        b.Property(a => a.MotivoDoCancelamento).HasMaxLength(300);
        // v121: o ajuste do dia (colunas novas, anuláveis; o ajuste do mês fica com as duas nulas).
        b.Property(a => a.ChaveDaLinha).HasMaxLength(120);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(a => a.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(a => new { a.ProfissionalId, a.Ano, a.Mes });
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}
