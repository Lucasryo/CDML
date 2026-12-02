using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

// O pagamento no balcão (docs/decisoes/pagamento-no-balcao.md). Só acrescenta tabelas: nenhuma coluna existente muda.

/// <summary>A tabela do particular: preço por tipo de atendimento (e, se quiser, código e profissional), com vigência. Nada se apaga.</summary>
internal sealed class MapeamentoDoPrecoDoParticular : IEntityTypeConfiguration<PrecoDoParticular>
{
    public void Configure(EntityTypeBuilder<PrecoDoParticular> b)
    {
        b.ToTable("PrecosDoParticular");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(p => p.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(p => p.Tipo).HasConversion<int>();
        b.Property(p => p.CodigoDoProcedimento).HasMaxLength(10);
        // Preço por especialidade e tipo de atendimento (dono, 24/11/2026): duas colunas anuláveis, sem chave estrangeira (só AddColumn).
        b.Property(p => p.Especialidade).HasMaxLength(PrecoDoParticular.EspecialidadeMaxima);
        b.Property(p => p.Descricao).HasMaxLength(PrecoDoParticular.DescricaoMaxima).IsRequired();
        b.Property(p => p.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(p => p.EncerradoPorNome).HasMaxLength(200);
        b.Ignore(p => p.Especificidade);
        b.HasIndex(p => new { p.Tipo, p.VigenteDe });
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>
/// Um recebimento no balcão, com as formas (uma linha por forma, ligada ao movimento que ela gerou). O número do comprovante e a
/// chave do clique são únicos: o duplo clique não lança duas vezes, e dois recebimentos no mesmo instante não pegam o mesmo número.
/// </summary>
internal sealed class MapeamentoDoRecebimentoNoBalcao : IEntityTypeConfiguration<RecebimentoNoBalcao>
{
    public void Configure(EntityTypeBuilder<RecebimentoNoBalcao> b)
    {
        b.ToTable("RecebimentosNoBalcao");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).ValueGeneratedNever();
        b.HasOne<Agendamento>().WithMany().HasForeignKey(r => r.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(r => r.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Titulo>().WithMany().HasForeignKey(r => r.TituloId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SessaoDeCaixa>().WithMany().HasForeignKey(r => r.SessaoDeCaixaId).OnDelete(DeleteBehavior.Restrict);
        b.Property(r => r.Referente).HasMaxLength(300).IsRequired();
        b.Property(r => r.Motivo).HasMaxLength(RegrasDoBalcao.MotivoMaximo);
        b.Property(r => r.RecebidoPorNome).HasMaxLength(200).IsRequired();
        b.Property(r => r.EstornoPedidoPorNome).HasMaxLength(200);
        b.Property(r => r.MotivoDoPedidoDeEstorno).HasMaxLength(RegrasDoBalcao.MotivoMaximo);
        b.Property(r => r.EstornadoPorNome).HasMaxLength(200);
        b.Property(r => r.MotivoDoEstorno).HasMaxLength(RegrasDoBalcao.MotivoMaximo);
        b.Ignore(r => r.ForaDaTabela);
        b.Ignore(r => r.Total);
        b.Ignore(r => r.Estornado);
        b.Ignore(r => r.EstornoPedido);
        b.Ignore(r => r.NumeroFormatado);
        b.Ignore(r => r.Codigo);

        b.HasIndex(r => r.Numero).IsUnique();
        b.HasIndex(r => r.ChaveDeIdempotencia).IsUnique();
        b.HasIndex(r => r.AgendamentoId);
        b.HasIndex(r => r.SessaoDeCaixaId);
        b.HasIndex(r => new { r.RecebidoPorId, r.Data });
        b.OwnsMany(r => r.Partes, p =>
        {
            p.ToTable("FormasDosRecebimentosNoBalcao");
            p.WithOwner().HasForeignKey("RecebimentoId");
            p.Property<int>("Id");
            p.HasKey("Id");
            p.Property(x => x.Forma).HasConversion<int>();
            p.Property(x => x.Autorizacao).HasMaxLength(RegrasDoBalcao.AutorizacaoMaxima);
            p.HasOne<Movimento>().WithMany().HasForeignKey(x => x.MovimentoId).OnDelete(DeleteBehavior.Restrict);
            p.HasIndex(x => x.MovimentoId).IsUnique();
        });
        b.Navigation(r => r.Partes).HasField("_partes").UsePropertyAccessMode(PropertyAccessMode.Field);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>O caixa do balcão (mesma chave da sessão de caixa): o fechamento cego, forma a forma, e a conferência do financeiro.</summary>
internal sealed class MapeamentoDoCaixaDoBalcao : IEntityTypeConfiguration<CaixaDoBalcao>
{
    public void Configure(EntityTypeBuilder<CaixaDoBalcao> b)
    {
        b.ToTable("CaixasDoBalcao");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();
        b.HasOne<SessaoDeCaixa>().WithOne().HasForeignKey<CaixaDoBalcao>(c => c.Id).OnDelete(DeleteBehavior.Restrict);
        b.Property(c => c.OperadorNome).HasMaxLength(200).IsRequired();
        b.Property(c => c.ConferidoPorNome).HasMaxLength(200);
        b.Property(c => c.ObservacaoDaConferencia).HasMaxLength(RegrasDoBalcao.MotivoMaximo);
        b.Ignore(c => c.Fechado);
        b.Ignore(c => c.Conferido);
        b.Ignore(c => c.Contado);
        b.Ignore(c => c.Esperado);
        b.Ignore(c => c.Diferenca);
        b.HasIndex(c => new { c.OperadorId, c.Data });
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>As contas do balcão (uma linha só, como a configuração do financeiro).</summary>
internal sealed class MapeamentoDaConfiguracaoDoBalcao : IEntityTypeConfiguration<ConfiguracaoDoBalcao>
{
    public void Configure(EntityTypeBuilder<ConfiguracaoDoBalcao> b)
    {
        b.ToTable("ConfiguracaoDoBalcao");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();
        b.HasOne<ContaFinanceira>().WithMany().HasForeignKey(c => c.ContaDoPixId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ContaFinanceira>().WithMany().HasForeignKey(c => c.ContaDosCartoesId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Categoria>().WithMany().HasForeignKey(c => c.CategoriaDaReceitaId).OnDelete(DeleteBehavior.Restrict);
        b.Property(c => c.AlteradaPorNome).HasMaxLength(200);
        b.Ignore(c => c.AvisoDoPacote); // calculado; a coluna é AvisoDoPacoteComSessoes (anulável: só acrescenta)
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>v106: a devolução de parte de um comprovante (tabela nova, só acréscimo).</summary>
internal sealed class MapeamentoDaDevolucaoNoBalcao : IEntityTypeConfiguration<DevolucaoNoBalcao>
{
    public void Configure(EntityTypeBuilder<DevolucaoNoBalcao> b)
    {
        b.ToTable("DevolucoesNoBalcao");
        b.HasKey(d => d.Id);
        b.Property(d => d.Id).ValueGeneratedNever();
        b.HasOne<RecebimentoNoBalcao>().WithMany().HasForeignKey(d => d.RecebimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(d => d.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Movimento>().WithMany().HasForeignKey(d => d.MovimentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(d => d.Forma).HasConversion<int>();
        b.Property(d => d.Motivo).HasMaxLength(RegrasDoBalcao.MotivoMaximo).IsRequired();
        b.Property(d => d.FeitaPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(d => d.RecebimentoId);
        b.HasIndex(d => d.MovimentoId).IsUnique();
        b.HasIndex(d => d.ChaveDeIdempotencia).IsUnique();
        b.HasIndex(d => d.Data);
    }
}
