using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

/// <summary>
/// A ficha do paciente: 1 para 1 com a contraparte (a chave É a da contraparte), para a pessoa ser uma só em recepção,
/// faturamento e financeiro. Só acrescenta tabela: a contraparte não muda.
/// </summary>
internal sealed class MapeamentoDoPaciente : IEntityTypeConfiguration<Paciente>
{
    public void Configure(EntityTypeBuilder<Paciente> b)
    {
        b.ToTable("Pacientes", t => t.HasCheckConstraint("CK_Pacientes_ResponsavelCpf", "\"ResponsavelCpf\" IS NULL OR \"ResponsavelCpf\" ~ '^[0-9]{11}$'"));
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.HasOne<Contraparte>().WithOne().HasForeignKey<Paciente>(p => p.Id).OnDelete(DeleteBehavior.Restrict);
        b.Property(p => p.NomeSocial).HasMaxLength(200);
        b.Property(p => p.Sexo).HasConversion<int>();
        b.Property(p => p.TelefoneSecundario).HasMaxLength(30);
        b.Property(p => p.ResponsavelNome).HasMaxLength(200);
        b.Property(p => p.ResponsavelParentesco).HasMaxLength(60);
        b.Property(p => p.ResponsavelTelefone).HasMaxLength(30);
        b.Property(p => p.ResponsavelCpf).HasMaxLength(11);
        b.Property(p => p.ObservacaoAdministrativa).HasMaxLength(Paciente.ObservacaoMaxima);
        b.Property(p => p.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(p => p.AlteradoPorNome).HasMaxLength(200);
        b.Property(p => p.MescladoPorNome).HasMaxLength(200);
        b.Property(p => p.MesclaPedidaPorNome).HasMaxLength(200); // v118 (M7): o pedido de mescla da recepção ao gerente
        b.Property(p => p.MotivoDoPedidoDeMescla).HasMaxLength(300);
        b.HasIndex(p => p.MescladoNoId).HasFilter("\"MescladoNoId\" IS NOT NULL");

        // A busca e o aviso de cadastro repetido (mesmo nome e nascimento) procuram por aqui.
        b.HasIndex(p => p.DataDeNascimento);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>A agenda do profissional (mesma chave do profissional), com os turnos da semana numa tabela própria.</summary>
internal sealed class MapeamentoDaAgendaDoProfissional : IEntityTypeConfiguration<AgendaDoProfissional>
{
    public void Configure(EntityTypeBuilder<AgendaDoProfissional> b)
    {
        b.ToTable("AgendasDosProfissionais");
        b.HasKey(a => a.Id);
        b.Property(a => a.Id).ValueGeneratedNever();
        b.HasOne<ProfissionalDaClinica>().WithOne().HasForeignKey<AgendaDoProfissional>(a => a.Id).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(a => a.UsuarioId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.ProcedimentoDaConsulta).HasMaxLength(10);
        b.Property(a => a.AlteradaPorNome).HasMaxLength(200).IsRequired();

        // Um usuário é um profissional só (a "Minha agenda" acha o profissional pelo usuário).
        b.HasIndex(a => a.UsuarioId).IsUnique().HasFilter("\"UsuarioId\" IS NOT NULL");
        b.HasOne<SalaDeAtendimento>().WithMany().HasForeignKey(a => a.SalaPadraoId).OnDelete(DeleteBehavior.Restrict);
        b.OwnsMany(a => a.Turnos, t =>
        {
            t.ToTable("TurnosDaAgenda");
            t.WithOwner().HasForeignKey("AgendaId");
            t.Property<int>("Id");
            t.HasKey("Id");
            t.Property(x => x.Dia).HasConversion<int>();
        });
        b.Navigation(a => a.Turnos).HasField("_turnos").UsePropertyAccessMode(PropertyAccessMode.Field);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoBloqueioDaAgenda : IEntityTypeConfiguration<BloqueioDaAgenda>
{
    public void Configure(EntityTypeBuilder<BloqueioDaAgenda> b)
    {
        b.ToTable("BloqueiosDaAgenda");
        b.HasKey(x => x.Id);
        // A reserva do pedido do portal só existe em memória (BloqueioDaAgenda.DaReserva): não é coluna.
        b.Ignore(x => x.PedidoDoPortalId);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(x => x.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Motivo).HasMaxLength(200).IsRequired();
        b.Property(x => x.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(x => x.RemovidoPorNome).HasMaxLength(200);
        b.HasIndex(x => new { x.De, x.Ate });
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>
/// O agendamento. Nada se apaga (cancelado guarda quem, quando e por quê). Versão (xmin) segura o duplo clique: duas pessoas
/// marcando o mesmo atendido não criam duas guias. A guia criada fica ligada (sem valor aqui).
/// </summary>
internal sealed class MapeamentoDoAgendamento : IEntityTypeConfiguration<Agendamento>
{
    public void Configure(EntityTypeBuilder<Agendamento> b)
    {
        b.ToTable("Agendamentos");
        b.Property(a => a.SemPacote).HasDefaultValue(false);
        b.HasKey(a => a.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(a => a.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(a => a.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(a => a.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Guia>().WithMany().HasForeignKey(a => a.GuiaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TipoDeAtendimentoDaAgenda>().WithMany().HasForeignKey(a => a.TipoDeAtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SerieDeAgendamentos>().WithMany().HasForeignKey(a => a.SerieId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.Tipo).HasConversion<int>();
        b.Property(a => a.Situacao).HasConversion<int>();
        b.Property(a => a.Guia).HasConversion<int>();
        b.Property(a => a.CodigoDoProcedimento).HasMaxLength(10);
        b.Property(a => a.Observacao).HasMaxLength(Agendamento.ObservacaoMaxima);
        b.Property(a => a.MotivoDoCancelamento).HasMaxLength(300);
        b.Property(a => a.MotivoDaGuiaPendente).HasMaxLength(300);
        b.Property(a => a.Prioridade).HasConversion<int>();
        b.HasOne<SalaDeAtendimento>().WithMany().HasForeignKey(a => a.SalaId).OnDelete(DeleteBehavior.Restrict);
        foreach (var nome in new[] { nameof(Agendamento.CriadoPorNome), nameof(Agendamento.ConfirmadoPorNome), nameof(Agendamento.ChegadaPorNome),
                     nameof(Agendamento.AtendidoPorNome), nameof(Agendamento.FaltaPorNome), nameof(Agendamento.CanceladoPorNome),
                     nameof(Agendamento.SaidaPorNome) })
        {
            b.Property<string>(nome).HasMaxLength(200);
        }

        b.Property(a => a.CriadoPorNome).IsRequired();
        b.Ignore(a => a.Fim);
        b.Ignore(a => a.Ocupa);
        b.Ignore(a => a.Aberto);

        // A agenda do dia por profissional, a fila do dia e o aviso da guia pendente leem por aqui.
        b.HasIndex(a => new { a.ProfissionalId, a.Data, a.Inicio });
        b.HasIndex(a => a.Data);
        b.HasIndex(a => a.PacienteId);
        b.HasIndex(a => a.Guia).HasFilter("\"Guia\" = 1");
        b.HasIndex(a => a.SerieId).HasFilter("\"SerieId\" IS NOT NULL");
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>As salas para onde se chama o paciente (nome único: o painel precisa distinguir).</summary>
internal sealed class MapeamentoDaSalaDeAtendimento : IEntityTypeConfiguration<SalaDeAtendimento>
{
    public void Configure(EntityTypeBuilder<SalaDeAtendimento> b)
    {
        b.ToTable("SalasDeAtendimento");
        b.HasKey(x => x.Id);
        b.Property(x => x.Nome).HasMaxLength(SalaDeAtendimento.NomeMaximo).IsRequired();
        b.Property(x => x.CriadaPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.Nome).IsUnique();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>
/// As chamadas do painel da sala de espera. LGPD: só o nome do painel (primeiro nome e inicial) e o nome da sala; o painel lê
/// só esta tabela. Nada se apaga (é a trilha de quem chamou).
/// </summary>
internal sealed class MapeamentoDaChamadaDoPaciente : IEntityTypeConfiguration<ChamadaDoPaciente>
{
    public void Configure(EntityTypeBuilder<ChamadaDoPaciente> b)
    {
        b.ToTable("ChamadasDosPacientes");
        b.HasKey(x => x.Id);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(x => x.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SalaDeAtendimento>().WithMany().HasForeignKey(x => x.SalaId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.NomeNoPainel).HasMaxLength(60).IsRequired();
        b.Property(x => x.Sala).HasMaxLength(SalaDeAtendimento.NomeMaximo).IsRequired();
        b.Property(x => x.ChamadaPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.ChamadaEm);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoContatoComPaciente : IEntityTypeConfiguration<ContatoComPaciente>
{
    public void Configure(EntityTypeBuilder<ContatoComPaciente> b)
    {
        b.ToTable("ContatosComPacientes");
        b.HasKey(x => x.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(x => x.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Meio).HasConversion<int>();
        b.Property(x => x.Resumo).HasMaxLength(ContatoComPaciente.ResumoMaximo).IsRequired();
        b.Property(x => x.RegistradoPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.PacienteId);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaDeclaracaoEmitida : IEntityTypeConfiguration<DeclaracaoEmitida>
{
    public void Configure(EntityTypeBuilder<DeclaracaoEmitida> b)
    {
        b.ToTable("DeclaracoesEmitidas");
        b.HasKey(x => x.Id);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(x => x.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(x => x.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Codigo).HasMaxLength(20).IsRequired();
        b.Property(x => x.EmitidaPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.PacienteId);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>Os limites da fila (uma linha só).</summary>
internal sealed class MapeamentoDasPreferenciasDaRecepcao : IEntityTypeConfiguration<PreferenciasDaRecepcao>
{
    public void Configure(EntityTypeBuilder<PreferenciasDaRecepcao> b)
    {
        b.ToTable("PreferenciasDaRecepcao");
        b.HasKey(x => x.Id);
        // Pedido pelo portal (dono, 22/11/2026): colunas novas, com o padrão para a linha que já existe.
        b.Property(x => x.HorasDeReservaDoPortal).HasDefaultValue(PedidoDeAgendamentoPadrao.Horas);
        b.Property(x => x.TiposNoPortal).HasDefaultValue(PedidoDeAgendamentoPadrao.Tipos);
        // v91 (sem grade): o horário da clínica e a duração padrão; colunas novas, com o padrão para a linha que já existe.
        b.Property(x => x.DiasDeFuncionamento).HasDefaultValue(HorarioDaClinicaPadrao.Dias);
        b.Property(x => x.AbreAs).HasDefaultValue(HorarioDaClinicaPadrao.Abre);
        b.Property(x => x.FechaAs).HasDefaultValue(HorarioDaClinicaPadrao.Fecha);
        b.Property(x => x.DuracaoPadraoEmMinutos).HasDefaultValue(HorarioDaClinicaPadrao.Duracao);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.AlteradaPorNome).HasMaxLength(200).IsRequired();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}
