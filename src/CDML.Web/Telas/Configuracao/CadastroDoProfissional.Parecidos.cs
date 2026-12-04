using CDML.Aplicacao.Cadastros.Profissionais;
using Microsoft.AspNetCore.Components;

namespace CDML.Web.Telas.Configuracao;

/// <summary>O cadastro que já existe e o e-mail digitado no guia (o login que vai para ele).</summary>
public sealed record UsarCadastroExistente(Guid ProfissionalId, string? Email);

/// <summary>
/// v111: o guia não deixa nascer o segundo cadastro da mesma pessoa. O parecido aparece no passo (JaExisteProfissional); enquanto a
/// pessoa não decide, o "Próximo" fica desligado, com o motivo à vista. "Usar este cadastro" troca o guia pelo editar do que já
/// existe, na aba Acesso, com o e-mail digitado; "É outra pessoa" segue, e o Cadastrar grava a escolha na trilha.
/// </summary>
public partial class CadastroDoProfissional
{
    /// <summary>"Usar este cadastro": quem abriu o guia (a Equipe) reabre no editar do cadastro que já existe.</summary>
    [Parameter] public EventCallback<UsarCadastroExistente> OnUsarExistente { get; set; }

    /// <summary>O e-mail que veio do guia: no editar, a aba Acesso já abre em "Criar o acesso agora" com ele.</summary>
    [Parameter] public string? EmailSugerido { get; set; }

    private readonly HashSet<Guid> _outrasPessoas = [];
    private bool _parecidoPendente;

    private const string MotivoDoParecido = "Já existe um cadastro parecido: use-o ou diga que é outra pessoa.";

    private void ParecidoPendente(bool pendente)
    {
        _parecidoPendente = pendente;
        StateHasChanged();
    }

    private void EOutraPessoa(ProfissionalParecido p) => _outrasPessoas.Add(p.ProfissionalId);

    private Task UsarExistenteAsync(ProfissionalParecido p) => OnUsarExistente.InvokeAsync(new UsarCadastroExistente(p.ProfissionalId, _f?.Email?.Trim()));
}
