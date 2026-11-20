using CDML.Aplicacao.Recursos;
using CDML.Dominio.Acesso;

namespace CDML.Web.Previa;

/// <summary>
/// Configuração › Recursos na prévia: o serviço de verdade sobre os dados fictícios, com um cache próprio. A prévia não tem
/// perfis no banco; os de partida entram aqui na primeira leitura, para a tela mostrar a escolha por perfil.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    private readonly CacheDosRecursos _cacheDosRecursos = new();
    private bool _perfisDaPreviaSemeados;

    public ServicoDeRecursos Recursos(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        lock (_trava)
        {
            if (!_perfisDaPreviaSemeados)
            {
                _perfisDaPreviaSemeados = true;
                if (!dados.Ler<Perfil>().Any())
                {
                    dados.Por(new Perfil(Perfil.NomeMaster, true, PerfilDePartida.Nenhum, []));
                    foreach (var (nome, partida) in CDML.Aplicacao.Acesso.PerfisDoSistema.DePartida) dados.Por(new Perfil(nome, false, partida, []));
                }
            }
        }

        return new ServicoDeRecursos(dados, usuario, relogio, _cacheDosRecursos, new AmbienteDosRecursos("Production"));
    }
}
