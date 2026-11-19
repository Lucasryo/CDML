using CDML.Aplicacao.Portal;

namespace CDML.Web.Telas.Recepcao.Portal;

/// <summary>
/// Guarda, só na memória da conexão de quem gerou (escopo do circuito) e por poucos minutos, o último acesso gerado, para a
/// folha de acesso A4 imprimir a senha provisória. A senha nunca vai ao banco, ao endereço da página nem ao log; ao sair da
/// conexão, some. Passado o prazo, a folha pede para gerar uma nova senha.
/// </summary>
public sealed class CofreDaFolhaDeAcesso(CDML.Aplicacao.Portas.IRelogio relogio)
{
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(15);

    private (AcessoGerado Acesso, DateTimeOffset Ate)? _guardado;

    public void Guardar(AcessoGerado acesso) => _guardado = (acesso, relogio.Agora + Validade);

    /// <summary>O acesso deste paciente, se ainda dentro do prazo; nulo se não há, venceu ou é de outro paciente.</summary>
    public AcessoGerado? Ler(Guid pacienteId) =>
        _guardado is { } g && g.Acesso.PacienteId == pacienteId && g.Ate > relogio.Agora ? g.Acesso : null;

    public void Esquecer() => _guardado = null;
}
