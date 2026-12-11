using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// v118 (A7 do "errei, e agora?"; decisão em docs/decisoes/registro-no-paciente-errado.md): o registro finalizado escrito no paciente
/// errado. Quem atendeu marca com motivo; o conteúdo é lacrado (nada se apaga), sai do prontuário deste paciente e, se escolhido, é
/// copiado para o atendimento do paciente certo no mesmo dia. A trilha leva o motivo, nunca o texto clínico.
/// </summary>
public sealed partial class ServicoDoConsultorio
{
    /// <summary>O tamanho de cada adendo da cópia, quando o paciente certo já finalizou (o adendo tem limite próprio).</summary>
    private const int PedacoDoAdendo = AdendoDaEvolucao.TextoMaximo;

    public Task<Resultado<IReadOnlyList<DestinoDaCopia>>> DestinosDaCopiaAsync(Guid atendimentoId, CancellationToken ct = default) =>
        ExecutarAsync<IReadOnlyList<DestinoDaCopia>>(PermissoesDoConsultorio.Atender, async () =>
        {
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            return await DestinosAsync(at, ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> MarcarNoPacienteErradoAsync(Guid atendimentoId, string? motivo, Guid? copiarPara, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            var adendos = await Dados.ListarAsync(Dados.Consultar<AdendoDaEvolucao>().Where(x => x.AtendimentoId == at.Id), ct).ConfigureAwait(false);
            var fichas = await Dados.ListarAsync(Dados.Consultar<FichaPreenchida>().Where(x => x.AtendimentoId == at.Id), ct).ConfigureAwait(false);
            var achados = await Dados.ListarAsync(Dados.Consultar<AchadoPorRegiao>().Where(x => x.AtendimentoId == at.Id), ct).ConfigureAwait(false);
            var adendosDoExame = await Dados.ListarAsync(Dados.Consultar<AdendoAoExamePorRegiao>().Where(x => x.AtendimentoId == at.Id), ct).ConfigureAwait(false);

            AtendimentoClinico? destino = null;
            if (copiarPara is { } para)
            {
                // Só um dos destinos oferecidos: outro atendimento do mesmo profissional, no mesmo dia, de outro paciente.
                if (!(await DestinosAsync(at, ct).ConfigureAwait(false)).Any(d => d.AtendimentoId == para))
                {
                    throw new RegraVioladaException("Este atendimento não pode receber a cópia: escolha um da lista.", "destino");
                }

                destino = await ObterAsync(Dados.Consultar<AtendimentoClinico>().Where(x => x.Id == para), "Atendimento do paciente certo não encontrado: recarregue a tela.",
                    "destino", ct).ConfigureAwait(false);
            }

            // Conteúdo e cópia saem ANTES de limpar o atendimento; a marca confere motivo, situação e se já foi marcado.
            var copia = RegistroRetiradoDoProntuario.TextoDaCopia(at, adendos);
            var conteudo = RegistroRetiradoDoProntuario.Montar(at, adendos, fichas, achados, adendosDoExame);
            at.MarcarNoPacienteErrado(motivo, AutorClinico, Agora);
            Dados.Adicionar(RegistroRetiradoDoProntuario.Lacrar(at, conteudo, at.MotivoDoPacienteErrado!, destino?.Id, AutorClinico, Agora));
            foreach (var x in adendos) Dados.Remover(x);
            foreach (var x in fichas) Dados.Remover(x);
            foreach (var x in achados) Dados.Remover(x);
            foreach (var x in adendosDoExame) Dados.Remover(x);

            if (destino is not null)
            {
                if (!destino.Finalizado)
                {
                    destino.ReceberCopia(copia, Agora);
                }
                else
                {
                    for (var i = 0; i < copia.Length; i += PedacoDoAdendo)
                    {
                        Dados.Adicionar(AdendoDaEvolucao.Registrar(destino, copia.Substring(i, Math.Min(PedacoDoAdendo, copia.Length - i)), AutorClinico, Agora));
                    }
                }

                Auditar("consultorio.copia-do-paciente-errado", nameof(AtendimentoClinico), destino.Id, "Recebeu a cópia de um registro lançado no paciente errado");
            }

            Auditar("consultorio.paciente-errado", nameof(AtendimentoClinico), at.Id,
                $"Registro marcado como lançado no paciente errado: {at.MotivoDoPacienteErrado}{(destino is null ? " (sem cópia)" : " (copiado para o paciente certo)")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private async Task<IReadOnlyList<DestinoDaCopia>> DestinosAsync(AtendimentoClinico at, CancellationToken ct)
    {
        var data = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(a => a.Id == at.AgendamentoId).Select(a => (DateOnly?)a.Data), ct).ConfigureAwait(false);
        if (data is not { } dia)
        {
            return [];
        }

        var linhas = await Dados.ListarAsync(
            from x in Dados.Ler<AtendimentoClinico>()
            join a in Dados.Ler<Agendamento>() on x.AgendamentoId equals a.Id
            join c in Dados.Ler<Contraparte>() on x.PacienteId equals c.Id
            where x.ProfissionalId == at.ProfissionalId && a.Data == dia && x.Id != at.Id && x.PacienteId != at.PacienteId
                && x.PacienteErradoEm == null && x.ImportadoDe == null
            orderby a.Inicio, x.Id
            select new { x.Id, c.Nome, a.Inicio, x.Situacao }, ct).ConfigureAwait(false);
        return linhas.Select(l => new DestinoDaCopia(l.Id, l.Nome, l.Inicio, l.Situacao != SituacaoDoAtendimentoClinico.Finalizado)).ToList();
    }
}
