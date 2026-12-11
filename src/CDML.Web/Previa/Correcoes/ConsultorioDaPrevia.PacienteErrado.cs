using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// v118 (A7) na prévia: o registro lançado no paciente errado. Arquivo à parte: o ConsultorioDaPrevia.cs é grande e não cresce
/// (conferir-tamanho; revisão da Qualidade).
/// </summary>
public sealed partial class ConsultorioDaPrevia
{
    private sealed partial class Na
    {
        // v118 (A7) na prévia: as mesmas regras do serviço (só quem atende, só o finalizado, motivo, destino do mesmo dia).
        private IEnumerable<Registro> Destinos(Registro r) => banco.Atendimentos.Values
            .Where(x => x.Profissional == r.Profissional && x.Data == r.Data && x.Id != r.Id && x.PacienteId != r.PacienteId && !x.SemAtendimento && x.PacienteErrado is null)
            .OrderBy(x => x.ChamadoEm ?? x.IniciadoEm ?? x.FinalizadoEm).ThenBy(x => x.Id);

        private static TimeOnly HoraDe(Registro r) =>
            (r.ChamadoEm ?? r.IniciadoEm ?? r.FinalizadoEm) is { } em ? TimeOnly.FromDateTime(em.ToOffset(TimeSpan.FromHours(-3)).DateTime) : TimeOnly.MinValue;

        public Task<IReadOnlyList<DestinoDaCopia>> DestinosDaCopiaAsync(Guid atendimentoId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DestinoDaCopia>>(!Atende || !banco.Atendimentos.TryGetValue(atendimentoId, out var r) ? [] :
                Destinos(r).Select(x => new DestinoDaCopia(x.Id, x.Paciente, HoraDe(x), x.Situacao != SituacaoDoAtendimentoClinico.Finalizado)).ToList());

        public Task<ResultadoDaAcao> MarcarNoPacienteErradoAsync(Guid atendimentoId, string? motivo, Guid? copiarPara, CancellationToken ct = default)
        {
            if (!banco.Atendimentos.TryGetValue(atendimentoId, out var r) || !Atende) return Task.FromResult(ResultadoDaAcao.Recusado("Atendimento não encontrado."));
            if (r.Situacao != SituacaoDoAtendimentoClinico.Finalizado || r.PacienteErrado is not null)
                return Task.FromResult(ResultadoDaAcao.Recusado("Este registro não pode ser marcado: recarregue a tela."));
            if (string.IsNullOrWhiteSpace(motivo)) return Task.FromResult(Campo("Motivo", "Diga o motivo (por exemplo: escrito no prontuário do paciente anterior)."));
            Registro? destino = null;
            if (copiarPara is { } para && (destino = Destinos(r).FirstOrDefault(x => x.Id == para)) is null)
                return Task.FromResult(Campo("Destino", "Este atendimento não pode receber a cópia: escolha um da lista."));

            var e = r.Evolucao;
            var copia = $"Copiado do registro lançado por engano no prontuário de outro paciente:{(e.Queixa is { } q ? "\nQueixa: " + q : null)}{(e.Texto is { } t ? "\n\n" + t : null)}"
                + string.Concat(r.Adendos.Select(a => $"\n\nAdendo ({a.Autor}): {a.Texto}"));
            r.PacienteErrado = new MarcaDePacienteErrado(relogio.Agora, r.Profissional, motivo.Trim());
            r.Evolucao = new EvolucaoInformada(null, null, null, null, null);
            r.Adendos.Clear();
            r.Achados.Clear();
            r.AdendosDoExame.Clear();
            if (destino is not null)
            {
                if (destino.Situacao == SituacaoDoAtendimentoClinico.Finalizado)
                    destino.Adendos.Add(new AdendoNaTela(Guid.NewGuid(), copia, destino.Profissional, relogio.Agora));
                else
                    destino.Evolucao = destino.Evolucao with { Texto = string.IsNullOrWhiteSpace(destino.Evolucao.Texto) ? copia : destino.Evolucao.Texto + "\n\n" + copia };
            }

            return Task.FromResult(ResultadoDaAcao.Feito(destino is null ? "Registro retirado deste prontuário" : "Registro retirado deste prontuário e copiado para o paciente certo"));
        }
    }
}
