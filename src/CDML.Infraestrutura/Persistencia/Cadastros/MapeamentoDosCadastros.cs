using CDML.Dominio.Cadastros;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Cadastros;

internal sealed class MapeamentoDaContraparte : IEntityTypeConfiguration<Contraparte>
{
    public void Configure(EntityTypeBuilder<Contraparte> b)
    {
        // CPF (11 dígitos) ou CNPJ, inclusive alfanumérico (12 letras maiúsculas ou dígitos + 2 dígitos); sempre sem máscara.
        b.ToTable("Contrapartes", t => t.HasCheckConstraint("CK_Contrapartes_Documento", "\"Documento\" IS NULL OR \"Documento\" ~ '^([0-9]{11}|[0-9A-Z]{12}[0-9]{2})$'"));
        b.HasKey(c => c.Id);
        b.Property(c => c.Nome).HasMaxLength(200).IsRequired();
        b.Property(c => c.NomeFantasia).HasMaxLength(200);
        b.Property(c => c.Documento).HasMaxLength(14);
        b.Property(c => c.Email).HasMaxLength(200);
        b.Property(c => c.Telefone).HasMaxLength(30);
        b.Property(c => c.Endereco).HasMaxLength(400);
        b.Property(c => c.Observacao).HasMaxLength(1000);
        b.OwnsOne(c => c.Consentimento, o =>
        {
            o.Property(x => x.Email).HasColumnName("ConsenteEmail");
            o.Property(x => x.WhatsApp).HasColumnName("ConsenteWhatsApp");
            o.Property(x => x.Sms).HasColumnName("ConsenteSms");
            o.Property(x => x.RegistradoEm).HasColumnName("ConsentimentoRegistradoEm");
            o.Property(x => x.RegistradoPor).HasColumnName("ConsentimentoRegistradoPor").HasMaxLength(200);
            o.Property(x => x.Origem).HasColumnName("ConsentimentoOrigem").HasMaxLength(300);
        });
        b.Navigation(c => c.Consentimento).IsRequired();
        b.HasIndex(c => c.Documento);
        b.HasIndex(c => new { c.Tipo, c.Nome });
        // Desempenho (docs/decisoes/banco-desempenho-e-indices.md): a lista de Pacientes abre pelos mais recentes (Tipo + CriadaEm): sem o índice,
        // ordenava todos os pacientes a cada página.
        b.HasIndex(c => new { c.Tipo, c.CriadaEm });
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaContaFinanceira : IEntityTypeConfiguration<ContaFinanceira>
{
    public void Configure(EntityTypeBuilder<ContaFinanceira> b)
    {
        b.ToTable("ContasFinanceiras");
        b.HasKey(c => c.Id);
        b.Property(c => c.Nome).HasMaxLength(120).IsRequired();
        b.Property(c => c.Banco).HasMaxLength(120);
        b.Property(c => c.Agencia).HasMaxLength(20);
        b.Property(c => c.Numero).HasMaxLength(30);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaCategoria : IEntityTypeConfiguration<Categoria>
{
    public void Configure(EntityTypeBuilder<Categoria> b)
    {
        b.ToTable("Categorias");
        b.HasKey(c => c.Id);
        b.Property(c => c.Codigo).HasMaxLength(20).IsRequired();
        b.Property(c => c.Nome).HasMaxLength(120).IsRequired();
        b.HasIndex(c => c.Codigo).IsUnique();
        b.HasOne<Categoria>().WithMany().HasForeignKey(c => c.PaiId).OnDelete(DeleteBehavior.Restrict);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoCentroDeCusto : IEntityTypeConfiguration<CentroDeCusto>
{
    public void Configure(EntityTypeBuilder<CentroDeCusto> b)
    {
        b.ToTable("CentrosDeCusto");
        b.HasKey(c => c.Id);
        b.Property(c => c.Codigo).HasMaxLength(20).IsRequired();
        b.Property(c => c.Nome).HasMaxLength(120).IsRequired();
        b.HasIndex(c => c.Codigo).IsUnique();
    }
}

internal sealed class MapeamentoDaFormaDePagamento : IEntityTypeConfiguration<FormaDePagamento>
{
    public void Configure(EntityTypeBuilder<FormaDePagamento> b)
    {
        b.ToTable("FormasDePagamento");
        b.HasKey(c => c.Id);
        b.Property(c => c.Nome).HasMaxLength(80).IsRequired();
        b.HasIndex(c => c.Nome).IsUnique();
    }
}

/// <summary>As especialidades da clínica (cadastro). Desativar não apaga: o nome segue guardado em quem o escolheu.</summary>
internal sealed class MapeamentoDaEspecialidadeDaClinica : IEntityTypeConfiguration<EspecialidadeDaClinica>
{
    public void Configure(EntityTypeBuilder<EspecialidadeDaClinica> b)
    {
        b.ToTable("EspecialidadesDaClinica");
        b.HasKey(e => e.Id);
        b.Property(e => e.Nome).HasMaxLength(EspecialidadeDaClinica.NomeMaximo).IsRequired();
        b.Property(e => e.TituloDoProfissional).HasMaxLength(EspecialidadeDaClinica.TituloMaximo);
        b.Property(e => e.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(e => e.AlteradoPorNome).HasMaxLength(200);
        // v89 (aditivo): o texto antigo "Quem atende" que não bateu com nenhum profissional, quando foi conferido e a dispensa.
        b.Property(e => e.TextoALigar).HasMaxLength(EspecialidadeDaClinica.TituloMaximo);
        // v93 (aditivo): o retorno grátis da consulta da especialidade, em dias (padrão 30; 0 = retorno cobrado).
        b.Property(e => e.RetornoGratisEmDias).HasDefaultValue(EspecialidadeDaClinica.RetornoGratisPadrao).HasSentinel(-1); // 0 vale (cobrado): só -1 cairia no padrão do banco
        b.HasIndex(e => e.Nome).IsUnique();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>v89 (aditivo): quem atende cada especialidade, escolhido entre os profissionais cadastrados.</summary>
internal sealed class MapeamentoDoProfissionalDaEspecialidade : IEntityTypeConfiguration<ProfissionalDaEspecialidade>
{
    public void Configure(EntityTypeBuilder<ProfissionalDaEspecialidade> b)
    {
        b.ToTable("ProfissionaisDasEspecialidades");
        b.HasKey(x => new { x.EspecialidadeId, x.ProfissionalId });
        b.Property(x => x.LigadoPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.ProfissionalId);
        b.HasOne<EspecialidadeDaClinica>().WithMany().HasForeignKey(x => x.EspecialidadeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CDML.Dominio.Faturamento.ProfissionalDaClinica>().WithMany().HasForeignKey(x => x.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        Convencoes.AplicarPadroes(b);
    }
}
