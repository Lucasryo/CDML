using CDML.Aplicacao.Portas;
using CDML.Web.Entrada.Sessao;

namespace CDML.Web.Previa;

/// <summary>
/// A prévia "sobre o banco" (Telas__PreviaNoBanco=true): todas as telas no MOTOR REAL, sobre o PostgreSQL da prévia, com os
/// mesmos registros da produção. Assim os números de uma tela batem com os de outra (bug bounty v13, B24). Da prévia, ficam só:
/// o "ver como" (este usuário, que limita as permissões ao perfil escolhido) e as bordas externas que nunca podem enviar de
/// verdade (consulta de CNPJ na Receita). E-mail e WhatsApp já ficam desligados sem configuração; o PIX já é o estático.
/// Plano: Shared/CDML/v13/previa-com-motor-real.md.
/// </summary>
public sealed class UsuarioComVerComo(UsuarioAtualDaSessao real, VerComoNaPrevia verComo) : IUsuarioAtual
{
    public Guid? Id => real.Id;

    public string Nome => real.Nome;

    /// <summary>A permissão da pessoa E a do perfil escolhido no "ver como" (o mesmo teto da barreira de cada tela).</summary>
    public bool Pode(string permissao) => real.Pode(permissao) && (real.Id is not { } id || verComo.Permite(id, permissao));
}

/// <summary>Na prévia, a consulta pública de CNPJ não sai para a internet: a pessoa preenche à mão.</summary>
public sealed class ConsultaDeCnpjDaPrevia : IConsultaDeCnpj
{
    public const string Frase = "Na prévia, a consulta à Receita fica desligada: preencha os dados à mão.";

    public Task<RespostaDeCnpj> ConsultarAsync(string cnpj, CancellationToken ct = default) =>
        Task.FromResult(new RespostaDeCnpj(DesfechoExterno.NaoConfigurado, null, Frase));
}
