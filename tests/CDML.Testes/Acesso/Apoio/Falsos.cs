using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Portas;

namespace CDML.Testes.Acesso.Apoio;

/// <summary>O relógio que o teste controla. Hora de Brasília, como o de verdade.</summary>
public sealed class RelogioFalso : IRelogio
{
    public DateTimeOffset Agora { get; set; } = new(2026, 11, 12, 9, 0, 0, TimeSpan.FromHours(-3));

    public DateOnly Hoje => DateOnly.FromDateTime(Agora.DateTime);

    public void Avancar(TimeSpan quanto) => Agora += quanto;
}

/// <summary>Quem está "logado" num teste de serviço.</summary>
public sealed class UsuarioAtualFalso : IUsuarioAtual
{
    public Guid? Id { get; set; }

    public string Nome { get; set; } = "Pessoa de Teste";

    public HashSet<string> Permissoes { get; } = new(StringComparer.Ordinal);

    public bool Pode(string permissao) => Permissoes.Contains(permissao);
}

public sealed class AvisoFalso : IAvisoDeMudancaDeAcesso
{
    public List<Guid> Mudaram { get; } = [];

    public int Tudo { get; private set; }

    public void Mudou(Guid usuarioId) => Mudaram.Add(usuarioId);

    public void MudouTudo() => Tudo++;
}

public sealed class EmailFalso : IEnvioDeEmail
{
    public bool Configurado { get; set; } = true;

    public DesfechoExterno Resposta { get; set; } = DesfechoExterno.Sucesso;

    public List<MensagemDeEmail> Enviadas { get; } = [];

    public Task<RespostaDeEmail> EnviarAsync(MensagemDeEmail mensagem, CancellationToken ct = default)
    {
        if (Resposta == DesfechoExterno.Sucesso)
        {
            Enviadas.Add(mensagem);
        }

        return Task.FromResult(new RespostaDeEmail(Resposta, Resposta == DesfechoExterno.Sucesso ? "id-falso" : null, null));
    }
}
