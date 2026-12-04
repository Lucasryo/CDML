using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Consultorio;

// Consultório v8: documentos do médico, modelos de ficha, textos prontos e CIDs favoritos. Tabelas novas (a migração é
// gerada na integração): DocumentosClinicos, ModelosDeTexto, CidsFavoritos, ModelosDeFicha + CamposDosModelosDeFicha,
// FichasPreenchidas + RespostasDasFichas.

/// <summary>O documento emitido no atendimento. Não se apaga; o código é único.</summary>
internal sealed class MapeamentoDoDocumentoClinico : IEntityTypeConfiguration<DocumentoClinico>
{
    public void Configure(EntityTypeBuilder<DocumentoClinico> b)
    {
        b.ToTable("DocumentosClinicos");
        b.HasKey(d => d.Id);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(d => d.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(d => d.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(d => d.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(d => d.Tipo).HasConversion<int>();
        b.Property(d => d.Codigo).HasMaxLength(20).IsRequired();
        b.Property(d => d.Titulo).HasMaxLength(DocumentoClinico.TituloMaximo).IsRequired();
        b.Property(d => d.Texto).HasMaxLength(DocumentoClinico.TextoMaximo);
        b.Property(d => d.Especialidade).HasMaxLength(DocumentoClinico.EspecialidadeMaxima);
        b.Property(d => d.Cid).HasMaxLength(5);
        b.Property(d => d.Itens).IsRequired();
        // v111: as medidas do laudo, estruturadas (coluna nova e anulável; os documentos que já existem ficam sem).
        b.Property(d => d.Medidas).HasColumnType("jsonb");
        b.Property(d => d.ProfissionalNome).HasMaxLength(200).IsRequired();
        b.HasIndex(d => d.Codigo).IsUnique();
        b.HasIndex(d => d.AtendimentoId);
        b.HasIndex(d => d.PacienteId);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoModeloDeTexto : IEntityTypeConfiguration<ModeloDeTexto>
{
    public void Configure(EntityTypeBuilder<ModeloDeTexto> b)
    {
        b.ToTable("ModelosDeTexto");
        b.HasKey(m => m.Id);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(m => m.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(m => m.Tipo).HasConversion<int>();
        b.Property(m => m.Nome).HasMaxLength(ModeloDeTexto.NomeMaximo).IsRequired();
        b.Property(m => m.Texto).HasMaxLength(ModeloDeTexto.TextoMaximo).IsRequired();
        // Modelo da evolução compartilhado com a clínica (dono, 22/11/2026): coluna nova, falso para os que já existem.
        b.Property(m => m.Compartilhado).HasDefaultValue(false);
        b.HasIndex(m => new { m.ProfissionalId, m.Tipo });
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>
/// v105 (dono, 02/12/2026): os modelos de documento da clínica, para todos os profissionais. TABELA NOVA (a migração é gerada na
/// integração, só acrescenta): ModelosDaClinica (Id, Tipo, Nome, Texto, Ativo, AlteradoEm, AlteradoPor, xmin).
/// </summary>
internal sealed class MapeamentoDoModeloDaClinica : IEntityTypeConfiguration<ModeloDaClinica>
{
    public void Configure(EntityTypeBuilder<ModeloDaClinica> b)
    {
        b.ToTable("ModelosDaClinica");
        b.HasKey(m => m.Id);
        b.Property(m => m.Tipo).HasConversion<int>();
        b.Property(m => m.Nome).HasMaxLength(ModeloDeTexto.NomeMaximo).IsRequired();
        b.Property(m => m.Texto).HasMaxLength(ModeloDeTexto.TextoMaximo).IsRequired();
        b.Property(m => m.AlteradoPor).HasMaxLength(200).IsRequired();
        b.HasIndex(m => new { m.Tipo, m.Ativo });
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>Um CID por profissional (índice único: o clique em dobro na estrela não grava dois).</summary>
internal sealed class MapeamentoDoCidFavorito : IEntityTypeConfiguration<CidFavorito>
{
    public void Configure(EntityTypeBuilder<CidFavorito> b)
    {
        b.ToTable("CidsFavoritos");
        b.HasKey(c => c.Id);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(c => c.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(c => c.Cid).HasMaxLength(5).IsRequired();
        b.Property(c => c.Descricao).HasMaxLength(CidFavorito.DescricaoMaxima);
        b.HasIndex(c => new { c.ProfissionalId, c.Cid }).IsUnique();
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoModeloDeFicha : IEntityTypeConfiguration<ModeloDeFicha>
{
    public void Configure(EntityTypeBuilder<ModeloDeFicha> b)
    {
        b.ToTable("ModelosDeFicha");
        b.HasKey(m => m.Id);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(m => m.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(m => m.Uso).HasConversion<int>();
        b.Property(m => m.Nome).HasMaxLength(ModeloDeFicha.NomeMaximo).IsRequired();
        b.Property(m => m.Especialidade).HasMaxLength(DocumentoClinico.EspecialidadeMaxima);
        b.HasIndex(m => m.ProfissionalId);
        b.HasIndex(m => m.Especialidade);
        b.OwnsMany(m => m.Campos, c =>
        {
            c.ToTable("CamposDosModelosDeFicha");
            c.WithOwner().HasForeignKey("ModeloId");
            c.Property<int>("Id");
            c.HasKey("Id");
            c.Property(x => x.Rotulo).HasMaxLength(CampoDoModelo.RotuloMaximo).IsRequired();
            c.Property(x => x.Tipo).HasConversion<int>();
            c.Property(x => x.Unidade).HasMaxLength(CampoDoModelo.UnidadeMaxima);
        });
        b.Navigation(m => m.Campos).HasField("_campos").UsePropertyAccessMode(PropertyAccessMode.Field);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>Uma ficha por atendimento e uso (índice único: duas abas não gravam duas anamneses).</summary>
internal sealed class MapeamentoDaFichaPreenchida : IEntityTypeConfiguration<FichaPreenchida>
{
    public void Configure(EntityTypeBuilder<FichaPreenchida> b)
    {
        b.ToTable("FichasPreenchidas");
        b.HasKey(f => f.Id);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(f => f.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ModeloDeFicha>().WithMany().HasForeignKey(f => f.ModeloId).OnDelete(DeleteBehavior.Restrict);
        b.Property(f => f.Uso).HasConversion<int>();
        b.Property(f => f.ModeloNome).HasMaxLength(ModeloDeFicha.NomeMaximo).IsRequired();
        b.HasIndex(f => new { f.AtendimentoId, f.Uso }).IsUnique();
        b.OwnsMany(f => f.Respostas, r =>
        {
            r.ToTable("RespostasDasFichas");
            r.WithOwner().HasForeignKey("FichaId");
            r.Property<int>("Id");
            r.HasKey("Id");
            r.Property(x => x.Rotulo).HasMaxLength(CampoDoModelo.RotuloMaximo).IsRequired();
            r.Property(x => x.Tipo).HasConversion<int>();
            r.Property(x => x.Unidade).HasMaxLength(CampoDoModelo.UnidadeMaxima);
            r.Property(x => x.Valor).HasMaxLength(FichaPreenchida.TextoMaximo);
        });
        b.Navigation(f => f.Respostas).HasField("_respostas").UsePropertyAccessMode(PropertyAccessMode.Field);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>
/// O kit por diagnóstico do médico (dono, 22/11/2026): tabela nova "KitsDeDiagnostico" (migração só acrescenta). As listas (CIDs,
/// itens da receita, exames) em text[], como as permissões do perfil.
/// </summary>
internal sealed class MapeamentoDoKitDeDiagnostico : IEntityTypeConfiguration<KitDeDiagnostico>
{
    public void Configure(EntityTypeBuilder<KitDeDiagnostico> b)
    {
        b.ToTable("KitsDeDiagnostico");
        b.HasKey(k => k.Id);
        b.Property(k => k.Id).ValueGeneratedNever();
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(k => k.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(k => k.Nome).HasMaxLength(KitDeDiagnostico.NomeMaximo).IsRequired();
        b.Property(k => k.Cids).HasColumnType("text[]");
        b.Property(k => k.ItensDaReceita).HasColumnType("text[]");
        b.Property(k => k.Exames).HasColumnType("text[]");
        b.Property(k => k.TextoDaEvolucao).HasMaxLength(KitDeDiagnostico.TextoMaximo);
        b.Property(k => k.Orientacoes).HasMaxLength(KitDeDiagnostico.OrientacoesMaximas);
        b.HasIndex(k => new { k.ProfissionalId, k.Ativo });
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}
