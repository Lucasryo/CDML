using CDML.Dominio.Portal;
using FluentAssertions;

namespace CDML.Testes.Seguranca;

/// <summary>
/// Auditoria de segurança, ponta 2: a senha provisória do portal vence em 72 horas, como a da equipe. O acesso continua; a
/// recepção gera outra. A senha que o paciente criou não vence. (O caminho inteiro, no banco: PortalDoPacienteTests.)
/// </summary>
public class SenhaProvisoriaDoPortalTests
{
    private static readonly DateTimeOffset Gerada = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Provisoria_vale_72_horas_e_a_nova_gerada_pela_recepcao_conta_de_novo()
    {
        var acesso = AcessoDoPaciente.Criar(Guid.NewGuid(), "ana.ficticia", "hash-ficticio", "Joana Recepção Fictícia", Gerada);

        AcessoDoPaciente.ValidadeDaSenhaProvisoria.Should().Be(TimeSpan.FromHours(72));
        acesso.ProvisoriaVencida(Gerada.AddHours(72)).Should().BeFalse("72 horas exatas ainda valem");
        acesso.ProvisoriaVencida(Gerada.AddHours(72).AddMinutes(1)).Should().BeTrue();
        acesso.Ativo.Should().BeTrue("vencer a senha não desativa o acesso");

        acesso.DefinirSenhaProvisoria("hash-novo-ficticio", Gerada.AddDays(5));
        acesso.ProvisoriaVencida(Gerada.AddDays(5).AddHours(71)).Should().BeFalse("\"Gerar nova senha\" dá mais 72 horas");
    }

    [Fact]
    public void Senha_criada_pelo_paciente_nao_vence()
    {
        var acesso = AcessoDoPaciente.Criar(Guid.NewGuid(), "ana.ficticia", "hash-ficticio", "Joana Recepção Fictícia", Gerada);
        acesso.TrocarSenha("hash-da-paciente");

        acesso.ProvisoriaVencida(Gerada.AddDays(400)).Should().BeFalse();
    }
}
