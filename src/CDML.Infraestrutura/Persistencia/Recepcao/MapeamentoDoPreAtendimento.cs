using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

/// <summary>
/// A autorização prévia de cada horário: uma por agendamento (índice único: o duplo clique não cria duas). A senha que vai para a
/// guia sai daqui. Nada se apaga; a versão (xmin) segura duas pessoas respondendo ao mesmo tempo.
/// </summary>
internal sealed class MapeamentoDaAutorizacaoDoAgendamento : IEntityTypeConfiguration<AutorizacaoDoAgendamento>
{
    public void Configure(EntityTypeBuilder<AutorizacaoDoAgendamento> b)
    {
        b.ToTable("AutorizacoesDosAgendamentos");
        b.HasKey(a => a.Id);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(a => a.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(a => a.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.CodigoDoProcedimento).HasMaxLength(10);
        b.Property(a => a.Situacao).HasConversion<int>();
        b.Property(a => a.Protocolo).HasMaxLength(AutorizacaoDoAgendamento.ProtocoloMaximo);
        b.Property(a => a.PedidaPorNome).HasMaxLength(200).IsRequired();
        b.Property(a => a.Senha).HasMaxLength(AutorizacaoDoAgendamento.SenhaMaxima);
        b.Property(a => a.MotivoDaNegativa).HasMaxLength(AutorizacaoDoAgendamento.MotivoMaximo);
        b.Property(a => a.RespondidaPorNome).HasMaxLength(200);
        b.HasIndex(a => a.AgendamentoId).IsUnique();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>As ligações recebidas (o indicador de ligações). Sem o número que ligou. Só se acrescenta.</summary>
internal sealed class MapeamentoDaLigacaoRecebida : IEntityTypeConfiguration<LigacaoRecebida>
{
    public void Configure(EntityTypeBuilder<LigacaoRecebida> b)
    {
        b.ToTable("LigacoesRecebidas");
        b.HasKey(l => l.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(l => l.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(l => l.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(l => l.Motivo).HasConversion<int>();
        b.Property(l => l.Observacao).HasMaxLength(LigacaoRecebida.ObservacaoMaxima);
        b.Property(l => l.RegistradaPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(l => l.RecebidaEm);
        b.HasIndex(l => l.PacienteId);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>
/// O pedido de exame em parceria (feito via convênio): nasce com o rascunho da guia, no mesmo salvamento. Uma guia por pedido
/// (índice único). Nada se apaga: o pedido errado se corrige cancelando a guia no faturamento.
/// </summary>
internal sealed class MapeamentoDoPedidoDeExameEmParceria : IEntityTypeConfiguration<PedidoDeExameEmParceria>
{
    public void Configure(EntityTypeBuilder<PedidoDeExameEmParceria> b)
    {
        b.ToTable("PedidosDeExameEmParceria");
        b.HasKey(p => p.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(p => p.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TipoDeAtendimentoDaAgenda>().WithMany().HasForeignKey(p => p.TipoDeAtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(p => p.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Guia>().WithMany().HasForeignKey(p => p.GuiaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DocumentoParaEntregar>().WithMany().HasForeignKey(p => p.DocumentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(p => p.Exame).HasMaxLength(TipoDeAtendimentoDaAgenda.NomeMaximo).IsRequired();
        b.Property(p => p.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(p => p.GuiaId).IsUnique();
        b.HasIndex(p => p.CriadoEm);
        Convencoes.AplicarPadroes(b);
    }
}
