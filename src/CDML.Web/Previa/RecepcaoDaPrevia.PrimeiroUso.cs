using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Previa;

/// <summary>
/// A prévia como no primeiro uso (dono, 26/11/2026: "Master sem nada cadastrado consegue abrir o caixa, receber e cadastrar preço"):
/// <see cref="EnderecoPrimeiroUso"/> fecha o caixa da pessoa logada, desativa as gavetas e apaga a configuração do balcão (categoria
/// da receita, contas do PIX e dos cartões). Com <c>?desfazer=1</c> tudo volta como estava (as gavetas, a configuração e o caixa
/// aberto), para o robô não deixar a prévia diferente para os outros. Só existe na prévia.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public const string EnderecoPrimeiroUso = "/previa/primeiro-uso";

    private sealed record EstadoAntesDoPrimeiroUso(IReadOnlyList<Guid> Gavetas, Guid? Pix, Guid? Cartoes, Guid? Categoria, Guid? GavetaAberta);

    private EstadoAntesDoPrimeiroUso? _antesDoPrimeiroUso;

    public async Task ComecarPrimeiroUsoAsync(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        var balcao = new ServicoDoBalcao(dados, usuario, relogio, _calendario, Pix(sp));
        var turno = await balcao.TurnoAsync().ConfigureAwait(false);
        var aberta = dados.Ler<SessaoDeCaixa>().FirstOrDefault(s => s.FechadaEm == null && s.OperadorId == usuario.Id)?.ContaFinanceiraId;
        if (turno.Estado == EstadoDoCaixaDoBalcao.Aberto) await balcao.FecharCaixaAsync(new ContagemDoCaixa(0m, 0m, 0m, 0m)).ConfigureAwait(false);
        lock (_trava)
        {
            var config = dados.Ler<ConfiguracaoDoBalcao>().First(c => c.Id == ConfiguracaoDoBalcao.IdUnico);
            var gavetas = dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico && c.Ativa).ToList();
            _antesDoPrimeiroUso ??= new EstadoAntesDoPrimeiroUso(gavetas.Select(g => g.Id).ToList(), config.ContaDoPixId, config.ContaDosCartoesId, config.CategoriaDaReceitaId, aberta);
            foreach (var g in gavetas) g.Desativar();
            config.Definir(null, null, null, new Autor(null, "Prévia"), relogio.Agora);
        }
    }

    public async Task DesfazerPrimeiroUsoAsync(IServiceProvider sp)
    {
        if (_antesDoPrimeiroUso is not { } antes) return;
        var (dados, usuario, relogio) = Partes(sp);
        var balcao = new ServicoDoBalcao(dados, usuario, relogio, _calendario, Pix(sp));
        if ((await balcao.TurnoAsync().ConfigureAwait(false)).Estado == EstadoDoCaixaDoBalcao.Aberto)
            await balcao.FecharCaixaAsync(new ContagemDoCaixa(0m, 0m, 0m, 0m)).ConfigureAwait(false);
        lock (_trava)
        {
            foreach (var g in dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico))
            {
                if (antes.Gavetas.Contains(g.Id)) g.Ativar(); else g.Desativar();
            }

            dados.Ler<ConfiguracaoDoBalcao>().First(c => c.Id == ConfiguracaoDoBalcao.IdUnico).Definir(antes.Pix, antes.Cartoes, antes.Categoria, new Autor(null, "Prévia"), relogio.Agora);
            _antesDoPrimeiroUso = null;
        }

        if (antes.GavetaAberta is { } gaveta) await balcao.AbrirCaixaAsync(gaveta, 0m).ConfigureAwait(false);
    }
}
