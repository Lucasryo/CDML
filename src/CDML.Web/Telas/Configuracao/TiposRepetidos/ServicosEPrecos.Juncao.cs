using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Ligacoes;

namespace CDML.Web.Telas.Configuracao;

/// <summary>"Juntar com outro" em Serviços e preços (v114), com o fechar e o subtítulo do pop-out do serviço.</summary>
public partial class ServicosEPrecos
{
    private (Guid Id, string Nome)? _juntarEm;
    private ChaveDoServico? _deOndeVeio;

    private void AbrirJuncao(Guid id, string nome)
    {
        _deOndeVeio = _aberto?.Chave;
        FecharServico();   // um pop-out de cada vez
        _juntarEm = (id, nome);
    }

    private async Task VoltarDaJuncaoAsync()
    {
        _juntarEm = null;
        if (_deOndeVeio is { } chave) await AbrirChaveAsync(chave);
    }

    private async Task JuntadoAsync()
    {
        _juntarEm = null;
        await CarregarAsync();
    }

    private void FecharServico()
    {
        _usoDoAberto = null;
        _aberto = null;
        _edicao = null;
        _excecao = null;
        _r = null;
    }

    private static string SubtituloDo(ServicoNaTela s)
    {
        if (s.Chave.Tipo == TipoDeServico.Geral) return "Vale para todo o tipo";
        var partes = new List<string> { ServicoDosServicosEPrecos.RotuloDoTipo(s.Chave.Tipo) };
        if (s.Chave.Tipo == TipoDeServico.Pacote && s.Sessoes is { } n) partes.Add($"{n} sessões");
        else if (s.DuracaoEmMinutos is { } d) partes.Add($"{d} min");
        if (!s.Ativo) partes.Add("desativado");
        return string.Join(" · ", partes);
    }
}
