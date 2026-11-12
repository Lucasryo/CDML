namespace CDML.Aplicacao.Portas;

/// <summary>Dados públicos de uma empresa, para preencher o cadastro de fornecedor.</summary>
public sealed record EmpresaConsultada(
    string Cnpj,
    string RazaoSocial,
    string? NomeFantasia,
    string? Situacao,
    string? Logradouro,
    string? Numero,
    string? Complemento,
    string? Bairro,
    string? Municipio,
    string? Uf,
    string? Cep,
    string? Telefone,
    string? Email);

public sealed record RespostaDeCnpj(DesfechoExterno Desfecho, EmpresaConsultada? Empresa, string? Mensagem);

/// <summary>Consulta pública de CNPJ. Só preenche: a pessoa confere antes de salvar.</summary>
public interface IConsultaDeCnpj
{
    Task<RespostaDeCnpj> ConsultarAsync(string cnpj, CancellationToken ct = default);
}
