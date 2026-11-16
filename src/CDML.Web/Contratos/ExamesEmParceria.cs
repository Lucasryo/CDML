using CDML.Aplicacao.Recepcao;

namespace CDML.Web.Contratos;

// O exame em parceria na tela (Pré-atendimento › Exames em parceria): o pedido que gera o rascunho da guia para o convênio
// parceiro. As formas de leitura são as do motor (CDML.Aplicacao.Recepcao.ContratosDosExamesEmParceria); nenhuma traz valor.
// A ação devolve ResultadoDaAcao: recusado = nada gravado, com a frase junto do campo.

public interface IExamesEmParceriaNaTela
{
    /// <summary>Os pedidos dos últimos 90 dias, do mais novo ao mais antigo, com o número e a situação da guia.</summary>
    Task<IReadOnlyList<PedidoEmParceriaNaTela>> ListarAsync(CancellationToken ct = default);

    /// <summary>A carteirinha do cadastro para aquele convênio e se ele exige autorização. Não grava nada.</summary>
    Task<PrevisaoDoPedidoEmParceria> PreverAsync(Guid pacienteId, Guid exameId, Guid convenioId, CancellationToken ct = default);

    /// <summary>Campos: Paciente, Exame, Convenio, Data, Carteirinha, Validade (da carteirinha), Senha, ValidadeDaSenha, Prometido.</summary>
    Task<ResultadoDaAcao> PedirAsync(DadosDoPedidoEmParceria dados, CancellationToken ct = default);
}
