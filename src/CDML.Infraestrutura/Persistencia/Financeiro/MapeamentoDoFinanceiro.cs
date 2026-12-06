using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

internal sealed class MapeamentoDoTitulo : IEntityTypeConfiguration<Titulo>
{
    public void Configure(EntityTypeBuilder<Titulo> b)
    {
        b.ToTable("Titulos");
        b.HasKey(t => t.Id);
        b.Property(t => t.Descricao).HasMaxLength(300).IsRequired();
        b.Property(t => t.Documento).HasMaxLength(60);
        b.Property(t => t.ChaveDeOrigem).HasMaxLength(120);
        b.Property(t => t.LinhaDigitavel).HasMaxLength(60);
        b.Property(t => t.Observacao).HasMaxLength(1000);
        b.Property(t => t.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(t => t.CanceladoPorNome).HasMaxLength(200);
        b.Property(t => t.MotivoDoCancelamento).HasMaxLength(500);
        b.Property(t => t.ADevolver); // v114: o que falta devolver ao paciente (coluna nova, só acréscimo)
        b.OwnsOne(t => t.Encargos, o =>
        {
            o.Property(x => x.MultaPercentual).HasColumnName("MultaPercentual");
            o.Property(x => x.JurosAoMesPercentual).HasColumnName("JurosAoMesPercentual");
        });
        b.Navigation(t => t.Encargos).IsRequired();
        b.OwnsMany(t => t.Rateio, o =>
        {
            o.ToTable("TitulosRateio");
            o.WithOwner().HasForeignKey("TituloId");
            o.Property<int>("Id");
            o.HasKey("Id");
            o.Property(x => x.Percentual).HasPrecision(5, 2);
            o.HasOne<CentroDeCusto>().WithMany().HasForeignKey(x => x.CentroDeCustoId).OnDelete(DeleteBehavior.Restrict);
        });
        b.HasMany(t => t.Parcelas).WithOne().HasForeignKey(p => p.TituloId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(t => t.Parcelas).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        b.Navigation(t => t.Rateio).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(t => t.ContraparteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Categoria>().WithMany().HasForeignKey(t => t.CategoriaId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(t => t.ChaveDeOrigem).IsUnique().HasFilter("\"ChaveDeOrigem\" IS NOT NULL");
        b.HasIndex(t => new { t.Natureza, t.Competencia });
        b.HasIndex(t => t.ContraparteId);
        b.HasIndex(t => t.RecorrenciaId);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaParcela : IEntityTypeConfiguration<Parcela>
{
    public void Configure(EntityTypeBuilder<Parcela> b)
    {
        b.ToTable("Parcelas");
        b.HasKey(p => p.Id);
        b.Property(p => p.AprovadaPorNome).HasMaxLength(200);
        b.Property(p => p.RecusadaPorNome).HasMaxLength(200);
        b.Property(p => p.MotivoDaRecusa).HasMaxLength(500);
        b.HasIndex(p => p.Vencimento);
        b.HasIndex(p => new { p.TituloId, p.Numero }).IsUnique();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoMovimento : IEntityTypeConfiguration<Movimento>
{
    public void Configure(EntityTypeBuilder<Movimento> b)
    {
        b.ToTable("Movimentos");
        b.HasKey(m => m.Id);
        b.Property(m => m.Descricao).HasMaxLength(300).IsRequired();
        b.Property(m => m.MotivoDoEstorno).HasMaxLength(500);
        b.Property(m => m.Observacao).HasMaxLength(500);
        b.Property(m => m.RegistradoPorNome).HasMaxLength(200).IsRequired();
        b.Property(m => m.ConciliadoPorNome).HasMaxLength(200);
        b.HasOne<ContaFinanceira>().WithMany().HasForeignKey(m => m.ContaFinanceiraId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Parcela>().WithMany().HasForeignKey(m => m.ParcelaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Titulo>().WithMany().HasForeignKey(m => m.TituloId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Movimento>().WithMany().HasForeignKey(m => m.EstornoDeId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(m => m.ChaveDeIdempotencia).IsUnique().HasFilter("\"ChaveDeIdempotencia\" IS NOT NULL");
        b.HasIndex(m => m.EstornoDeId).IsUnique().HasFilter("\"EstornoDeId\" IS NOT NULL");
        b.HasIndex(m => new { m.ContaFinanceiraId, m.Data });
        b.HasIndex(m => m.LinhaDoExtratoId);
        b.HasIndex(m => m.SessaoDeCaixaId);
        b.HasIndex(m => m.TransferenciaId);
        // Desempenho (docs/decisoes/banco-desempenho-e-indices.md): "o último pagamento de quem" (sugestão de forma e conta na lista das contas e no
        // lançamento) lia a tabela inteira por linha da página; com o índice, uma descida só.
        b.HasIndex(m => new { m.ContraparteId, m.RegistradoEm });
        Convencoes.AplicarPadroes(b);

        // v112: troca de forma, estorno e conciliação mexem no mesmo lançamento; a segunda gravação concorrente é recusada.
        Convencoes.Versionar(b);
    }
}

internal sealed class MapeamentoDaSessaoDeCaixa : IEntityTypeConfiguration<SessaoDeCaixa>
{
    public void Configure(EntityTypeBuilder<SessaoDeCaixa> b)
    {
        b.ToTable("SessoesDeCaixa");
        b.HasKey(s => s.Id);
        b.Property(s => s.OperadorNome).HasMaxLength(200).IsRequired();
        b.Property(s => s.JustificativaNaAbertura).HasMaxLength(500);
        b.Property(s => s.JustificativaNoFechamento).HasMaxLength(500);
        b.Property(s => s.ReabertaPorNome).HasMaxLength(200);
        b.Property(s => s.MotivoDaReabertura).HasMaxLength(500);
        b.HasOne<ContaFinanceira>().WithMany().HasForeignKey(s => s.ContaFinanceiraId).OnDelete(DeleteBehavior.Restrict);

        // Uma sessão aberta por caixa físico, no máximo: duas pessoas não contam a mesma gaveta.
        b.HasIndex(s => s.ContaFinanceiraId).IsUnique().HasFilter("\"FechadaEm\" IS NULL").HasDatabaseName("IX_SessoesDeCaixa_UmaAbertaPorConta");
        b.HasIndex(s => s.AbertaEm);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoFechamentoDeMes : IEntityTypeConfiguration<FechamentoDeMes>
{
    public void Configure(EntityTypeBuilder<FechamentoDeMes> b)
    {
        b.ToTable("FechamentosDeMes");
        b.HasKey(f => f.Id);
        b.Property(f => f.FechadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(f => f.ReabertoPorNome).HasMaxLength(200);
        b.Property(f => f.MotivoDaReabertura).HasMaxLength(500);
        b.HasIndex(f => new { f.Ano, f.Mes }).IsUnique().HasFilter("\"ReabertoEm\" IS NULL").HasDatabaseName("IX_FechamentosDeMes_UmVigente");
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaRecorrencia : IEntityTypeConfiguration<Recorrencia>
{
    public void Configure(EntityTypeBuilder<Recorrencia> b)
    {
        b.ToTable("Recorrencias");
        b.HasKey(r => r.Id);
        b.Property(r => r.Descricao).HasMaxLength(300).IsRequired();
        b.Property(r => r.CriadaPorNome).HasMaxLength(200).IsRequired();
        b.OwnsMany(r => r.Rateio, o =>
        {
            o.ToTable("RecorrenciasRateio");
            o.WithOwner().HasForeignKey("RecorrenciaId");
            o.Property<int>("Id");
            o.HasKey("Id");
            o.Property(x => x.Percentual).HasPrecision(5, 2);
        });
        b.Navigation(r => r.Rateio).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(r => r.ContraparteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Categoria>().WithMany().HasForeignKey(r => r.CategoriaId).OnDelete(DeleteBehavior.Restrict);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaAuditoria : IEntityTypeConfiguration<RegistroDeAuditoria>
{
    public void Configure(EntityTypeBuilder<RegistroDeAuditoria> b)
    {
        b.ToTable("TrilhaDoFinanceiro");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).UseIdentityAlwaysColumn();
        b.Property(r => r.UsuarioNome).HasMaxLength(200).IsRequired();
        b.Property(r => r.Acao).HasMaxLength(60).IsRequired();
        b.Property(r => r.Entidade).HasMaxLength(60).IsRequired();
        b.Property(r => r.Resumo).HasMaxLength(500).IsRequired();
        b.Property(r => r.Motivo).HasMaxLength(500);
        b.HasIndex(r => new { r.Entidade, r.EntidadeId });
        b.HasIndex(r => r.Momento);
        // Desempenho (docs/decisoes/banco-desempenho-e-indices.md): o histórico do título, da guia e do balcão filtra só pelo EntidadeId (sem a Entidade),
        // e o índice composto acima começa pela Entidade: o detalhe lia a trilha inteira, a tabela que mais cresce.
        b.HasIndex(r => r.EntidadeId);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaConfiguracao : IEntityTypeConfiguration<ConfiguracaoDoFinanceiro>
{
    public void Configure(EntityTypeBuilder<ConfiguracaoDoFinanceiro> b)
    {
        b.ToTable("ConfiguracaoDoFinanceiro");
        b.HasKey(c => c.Id);
        b.Property(c => c.ChavePix).HasMaxLength(77);
        b.Property(c => c.NomeDoRecebedor).HasMaxLength(25);
        b.Property(c => c.CidadeDoRecebedor).HasMaxLength(15);
        b.Property(c => c.DocumentoDoRecebedor).HasMaxLength(20);
        b.Property(c => c.EnderecoNoRecibo).HasMaxLength(300);
        b.Property(c => c.NomeDaClinica).HasMaxLength(120);
        b.Property(c => c.RazaoSocial).HasMaxLength(200);
        b.Property(c => c.TelefoneDaClinica).HasMaxLength(30);
        b.Property(c => c.Cnes).HasMaxLength(7);
        b.Property(c => c.CidadeDaClinica).HasMaxLength(ConfiguracaoDoFinanceiro.CidadeMaxima);
        b.Property(c => c.UfDaClinica).HasMaxLength(2);
        b.Property(c => c.AlteradaPorNome).HasMaxLength(200);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoAnexo : IEntityTypeConfiguration<Anexo>
{
    public void Configure(EntityTypeBuilder<Anexo> b)
    {
        b.ToTable("Anexos");
        b.HasKey(a => a.Id);
        b.Property(a => a.Chave).HasMaxLength(100).IsRequired();
        b.Property(a => a.NomeOriginal).HasMaxLength(260).IsRequired();
        b.Property(a => a.TipoDeConteudo).HasMaxLength(120).IsRequired();
        b.Property(a => a.Sha256).HasMaxLength(64).IsRequired();
        b.Property(a => a.AnexadoPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(a => new { a.Dono, a.DonoId, a.Sha256 }).IsUnique();
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>Rodada v84: a nota fiscal importada do XML; a chave é única (a mesma nota nunca entra duas vezes).</summary>
internal sealed class MapeamentoDaNotaFiscalImportada : IEntityTypeConfiguration<NotaFiscalImportada>
{
    public void Configure(EntityTypeBuilder<NotaFiscalImportada> b)
    {
        b.ToTable("NotasFiscaisImportadas");
        b.HasKey(n => n.Id);
        b.Property(n => n.Chave).HasMaxLength(NotaFiscalImportada.ChaveMaxima).IsRequired();
        b.Property(n => n.Numero).HasMaxLength(20).IsRequired();
        b.Property(n => n.Serie).HasMaxLength(10);
        b.Property(n => n.EmitenteDocumento).HasMaxLength(14).IsRequired();
        b.Property(n => n.EmitenteNome).HasMaxLength(200).IsRequired();
        b.Property(n => n.DestinatarioDocumento).HasMaxLength(14);
        b.Property(n => n.DestinatarioNome).HasMaxLength(200);
        b.Property(n => n.ImportadaPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(n => n.Chave).IsUnique();
        b.HasIndex(n => n.TituloId);
        b.HasIndex(n => n.Emissao);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoRecibo : IEntityTypeConfiguration<Recibo>
{
    public void Configure(EntityTypeBuilder<Recibo> b)
    {
        b.ToTable("Recibos");
        b.HasKey(r => r.Id);
        b.Property(r => r.PagadorNome).HasMaxLength(200).IsRequired();
        b.Property(r => r.PagadorDocumento).HasMaxLength(20);
        b.Property(r => r.Referente).HasMaxLength(400).IsRequired();
        b.Property(r => r.FormaDePagamento).HasMaxLength(80);
        b.Property(r => r.EmitidoPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(r => r.Numero).IsUnique();
        b.HasIndex(r => r.MovimentoId).IsUnique();
        b.Property(r => r.CodigoDeConferencia).HasMaxLength(12);
        b.Property(r => r.BeneficiarioNome).HasMaxLength(200);
        b.Property(r => r.BeneficiarioDocumento).HasMaxLength(20);
        b.Property(r => r.CanceladoPorNome).HasMaxLength(200);
        b.Property(r => r.MotivoDoCancelamento).HasMaxLength(300);
        b.Ignore(r => r.Cancelado);
        b.Ignore(r => r.Identificacao);
        b.HasIndex(r => new { r.Ano, r.NumeroNoAno }).IsUnique().HasFilter("\"Ano\" > 0").HasDatabaseName("IX_Recibos_NumeroNoAno");
        b.HasIndex(r => r.CodigoDeConferencia).IsUnique().HasFilter("\"CodigoDeConferencia\" IS NOT NULL");
        b.HasOne<Movimento>().WithMany().HasForeignKey(r => r.MovimentoId).OnDelete(DeleteBehavior.Restrict);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoExtratoImportado : IEntityTypeConfiguration<ExtratoImportado>
{
    public void Configure(EntityTypeBuilder<ExtratoImportado> b)
    {
        b.ToTable("ExtratosImportados");
        b.HasKey(e => e.Id);
        b.Property(e => e.NomeDoArquivo).HasMaxLength(260).IsRequired();
        b.Property(e => e.ChaveDoArquivo).HasMaxLength(100).IsRequired();
        b.Property(e => e.ImportadoPorNome).HasMaxLength(200).IsRequired();
        b.HasOne<ContaFinanceira>().WithMany().HasForeignKey(e => e.ContaFinanceiraId).OnDelete(DeleteBehavior.Restrict);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaLinhaDoExtrato : IEntityTypeConfiguration<LinhaDoExtrato>
{
    public void Configure(EntityTypeBuilder<LinhaDoExtrato> b)
    {
        b.ToTable("LinhasDoExtrato");
        b.HasKey(l => l.Id);
        b.Property(l => l.Descricao).HasMaxLength(400).IsRequired();
        b.Property(l => l.IdentificadorNoBanco).HasMaxLength(100);
        b.Property(l => l.Documento).HasMaxLength(60);
        b.Property(l => l.ChaveDeDuplicidade).HasMaxLength(120).IsRequired();
        b.Property(l => l.ResolvidaPorNome).HasMaxLength(200);
        b.Property(l => l.MotivoIgnorada).HasMaxLength(300);
        b.HasOne<ExtratoImportado>().WithMany().HasForeignKey(l => l.ExtratoImportadoId).OnDelete(DeleteBehavior.Restrict);

        // A mesma linha do banco nunca entra duas vezes na mesma conta.
        b.HasIndex(l => new { l.ContaFinanceiraId, l.ChaveDeDuplicidade }).IsUnique();
        b.HasIndex(l => new { l.ContaFinanceiraId, l.Data });
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaRegraDeConciliacao : IEntityTypeConfiguration<RegraDeConciliacao>
{
    public void Configure(EntityTypeBuilder<RegraDeConciliacao> b)
    {
        b.ToTable("RegrasDeConciliacao");
        b.HasKey(r => r.Id);
        b.Property(r => r.Padrao).HasMaxLength(400).IsRequired();
        b.HasIndex(r => new { r.ContaFinanceiraId, r.Padrao, r.Sentido }).IsUnique();
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoFeriadoLocal : IEntityTypeConfiguration<FeriadoLocal>
{
    public void Configure(EntityTypeBuilder<FeriadoLocal> b)
    {
        b.ToTable("FeriadosLocais");
        b.HasKey(f => f.Id);
        b.Property(f => f.Nome).HasMaxLength(120).IsRequired();
        b.Property(f => f.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(f => f.Data).IsUnique();
        Convencoes.AplicarPadroes(b);
    }
}
