using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// v120 (dono, 15/12/2026): o médico clicou "Atender" no paciente errado e o B22 (um atendimento por vez) o travou, sem desfazer.
/// "Devolver à espera": só quem atende, só no atendimento de hoje sem nada lançado (<see cref="OQueTemNoAtendimento"/>); o texto fica como rascunho. O paciente
/// volta a aguardar com a chegada como estava (a que o próprio Atender registrou sai: ver <see cref="Agendamento.DevolverAEspera"/>); o mesmo atendimento é retomado no próximo "Atender". A trilha diz quem e quando.
/// </summary>
public sealed partial class ServicoDoConsultorio
{
    public Task<Resultado> DevolverAEsperaAsync(Guid atendimentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.DevolverAtendimentoAEspera, async () =>
        {
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            if (at.Finalizado)
            {
                throw new RegraVioladaException("O atendimento já foi finalizado: não volta à espera.", "atendimento");
            }

            var a = await ObterAsync(Dados.Consultar<Agendamento>().Where(x => x.Id == at.AgendamentoId), "Agendamento não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            if (a.Data != Hoje)
            {
                throw new RegraVioladaException("Só o atendimento de hoje volta à espera.", "atendimento");
            }

            var tem = await OQueTemNoAtendimento.LerAsync(Dados, at, ct).ConfigureAwait(false);
            if (tem.Count > 0)
            {
                throw new RegraVioladaException(OQueTemNoAtendimento.Frase(tem), "atendimento");
            }

            at.DevolverAEspera();
            var chegadaSaiu = a.DevolverAEspera(Autor.Nome);
            Auditar("consultorio.devolvido-a-espera", nameof(AtendimentoClinico), at.Id, $"Atendimento devolvido à espera às {Agora:HH\\:mm} (aberto por engano)"
                + (chegadaSaiu ? "; a chegada registrada pelo Atender saiu: o paciente não tinha chegado" : string.Empty));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
}
