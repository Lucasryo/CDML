using CDML.Dominio.Cadastros;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

// Recepção v8, parte A: OrcamentosDoParticular, ItensDoOrcamento, FotosDosPacientes. SenhasDeChegada continua mapeada, sem uso
// (a senha saiu na rodada v13; a tabela fica com o que já foi gravado).

internal sealed class MapeamentoDaSenhaDeChegada : IEntityTypeConfiguration<SenhaDeChegada>
{
    public void Configure(EntityTypeBuilder<SenhaDeChegada> b)
    {
        b.ToTable("SenhasDeChegada");
        b.HasKey(s => s.Id);
        b.Property(s => s.Nome).HasMaxLength(SenhaDeChegada.NomeMaximo).IsRequired();
        b.Property(s => s.Sala).HasMaxLength(SenhaDeChegada.SalaMaxima);
        b.Property(s => s.EmitidaPorNome).HasMaxLength(200).IsRequired();
        b.Property(s => s.Situacao).HasConversion<int>();
        b.HasOne<Contraparte>().WithMany().HasForeignKey(s => s.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(s => new { s.Data, s.Numero }).IsUnique();
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoOrcamentoDoParticular : IEntityTypeConfiguration<OrcamentoDoParticular>
{
    public void Configure(EntityTypeBuilder<OrcamentoDoParticular> b)
    {
        b.ToTable("OrcamentosDoParticular");
        b.HasKey(o => o.Id);
        b.Property(o => o.Nome).HasMaxLength(OrcamentoDoParticular.NomeMaximo).IsRequired();
        b.Property(o => o.Telefone).HasMaxLength(20);
        b.Property(o => o.Observacao).HasMaxLength(OrcamentoDoParticular.ObservacaoMaxima);
        b.Property(o => o.CriadoPorNome).HasMaxLength(200).IsRequired();
        // v115 (revisão de concorrência): a situação é a marca de versão. O orçamento só muda ao sair de Aberto (converter em
        // horário ou pacote, recusar no balcão ou no portal), e cada saída grava "UPDATE ... WHERE Situacao = Aberto": a segunda
        // a chegar não acha a linha e volta como gravação concorrente, em vez de gravar por cima. Sem coluna nova, sem migração.
        b.Property(o => o.Situacao).HasConversion<int>().IsConcurrencyToken();
        b.HasOne<Contraparte>().WithMany().HasForeignKey(o => o.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(o => o.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(o => o.Itens).WithOne().HasForeignKey(i => i.OrcamentoId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(o => o.Itens).HasField("_itens").UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        b.Ignore(o => o.Subtotal);
        b.Ignore(o => o.Total);
        b.HasIndex(o => o.Numero).IsUnique();
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoItemDoOrcamento : IEntityTypeConfiguration<ItemDoOrcamento>
{
    public void Configure(EntityTypeBuilder<ItemDoOrcamento> b)
    {
        b.ToTable("ItensDoOrcamento");
        b.HasKey(i => i.Id);
        b.Property(i => i.Id).ValueGeneratedNever();
        b.Property(i => i.Descricao).HasMaxLength(ItemDoOrcamento.DescricaoMaxima).IsRequired();
        b.HasOne<PrecoDoParticular>().WithMany().HasForeignKey(i => i.PrecoId).OnDelete(DeleteBehavior.Restrict);
        b.Ignore(i => i.Total);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaFotoDoPaciente : IEntityTypeConfiguration<FotoDoPaciente>
{
    public void Configure(EntityTypeBuilder<FotoDoPaciente> b)
    {
        b.ToTable("FotosDosPacientes");
        b.HasKey(f => f.PacienteId);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(f => f.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(f => f.Conteudo).IsRequired();
        b.Property(f => f.TipoDeConteudo).HasMaxLength(40).IsRequired();
        b.Property(f => f.TiradaPorNome).HasMaxLength(200).IsRequired();
        Convencoes.AplicarPadroes(b);
    }
}
