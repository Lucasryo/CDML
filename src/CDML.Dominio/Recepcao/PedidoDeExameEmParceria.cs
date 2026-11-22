namespace CDML.Dominio.Recepcao;

/// <summary>
/// A linha do antigo pedido de exame em parceria (tabela PedidosDeExameEmParceria). Os exames em parceria saíram do sistema
/// (dono, 22/11/2026): nenhum código lê nem grava esta tabela. A classe e o mapeamento ficam só para o EF não gerar migração
/// que a apague (as migrações só acrescentam, e a produção pode ter linhas antigas; as guias que nasceram com o pedido seguem
/// no faturamento). Ver docs/decisoes/remocao-triagem-e-exames-em-parceria.md.
/// </summary>
public sealed class PedidoDeExameEmParceria
{
    private PedidoDeExameEmParceria()
    {
        Exame = string.Empty;
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid TipoDeAtendimentoId { get; private set; }

    /// <summary>O nome do exame no dia do pedido (o cadastro pode ser renomeado depois; o pedido guarda o que foi pedido).</summary>
    public string Exame { get; private set; }

    /// <summary>O convênio parceiro que faz o exame e recebe a guia.</summary>
    public Guid ConvenioId { get; private set; }

    /// <summary>O dia do exame (vai na guia como a data do atendimento).</summary>
    public DateOnly DataDoExame { get; private set; }

    /// <summary>O rascunho da guia que nasceu com o pedido.</summary>
    public Guid GuiaId { get; private set; }

    /// <summary>O protocolo do resultado em "Documentos para entregar", quando a recepção pediu para acompanhar.</summary>
    public Guid? DocumentoId { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }
}
