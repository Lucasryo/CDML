using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Previa;

/// <summary>
/// Consultório v8 na prévia: a agenda do médico roda o serviço de verdade (ServicoDaAgendaDoMedico) sobre os dados da recepção da
/// prévia, para a Mesa da recepção ver a ausência avisada. A tabela do particular ganha procedimentos com código (fictícios),
/// uma vez, para o atendimento ter o que marcar.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    private bool _procedimentosV8;

    internal (IDadosDoFinanceiro Dados, IUsuarioAtual Usuario, IRelogio Relogio) PartesDoConsultorioV8(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        lock (_trava)
        {
            if (!_procedimentosV8)
            {
                _procedimentosV8 = true;
                var autor = new Autor(UsuarioDaPrevia.IdFixo, "Gestão da prévia");
                var de = relogio.Hoje.AddDays(-60);
                foreach (var (codigo, descricao, valor) in new[]
                {
                    ("30101310", "Curativo simples", 45.50m),
                    ("40101010", "Eletrocardiograma", 62.90m),
                    ("20103344", "Aplicação de injeção intramuscular", 18.00m),
                    ("30101018", "Retirada de pontos", 38.00m),
                    ("41301307", "Nebulização", 27.50m),
                })
                {
                    dados.Por(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, codigo, null, descricao, valor, de, autor, relogio.Agora));
                }
            }
        }

        return (dados, usuario, relogio);
    }
}
