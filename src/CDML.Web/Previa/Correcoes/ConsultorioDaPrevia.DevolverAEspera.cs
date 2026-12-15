using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// v120 na prévia: "Devolver à espera", com as mesmas regras do serviço (só quem atende, hoje, aberto, nada pendurado; o texto
/// da evolução fica como rascunho). Arquivo à parte: o ConsultorioDaPrevia.cs não cresce (conferir-tamanho).
/// </summary>
public sealed partial class ConsultorioDaPrevia
{
    private sealed partial class Na
    {
        private bool Devolve => Atende && usuario.Pode(PermissoesDoConsultorio.DevolverAtendimentoAEspera);

        private static bool Aberto(Registro r) =>
            r.Situacao is SituacaoDoAtendimentoClinico.EmAtendimento or SituacaoDoAtendimentoClinico.Chamado && !r.SemAtendimento;

        /// <summary>O que está pendurado no atendimento da prévia, nas palavras do serviço (<see cref="OQueTemNoAtendimento"/>).</summary>
        private List<string> Pendurado(Registro r)
        {
            var tem = new List<string>();
            // Como o serviço: o documento cancelado na central não pendura mais nada.
            bool Vale(Guid id) => sp.GetService<ClinicoDaPrevia>()?.CanceladoNaPrevia(id) != true && !recepcao.CanceladoNaPrevia(sp, id);
            if (r.Adendos.Count > 0) tem.Add("adendo");
            if (r.Prescricoes.Any(x => Vale(x.Id))) tem.Add("receita");
            if (r.Atestados.Any(x => Vale(x.Id))) tem.Add("atestado");
            if (r.Exames.Any(x => Vale(x.Id))) tem.Add("pedido de exame");
            if (banco.Anexos.Values.Any(a => a.Dados.AtendimentoId == r.Id)) tem.Add("anexo");
            if (r.Achados.Count > 0 || r.AdendosDoExame.Count > 0) tem.Add("achado no mapa do corpo");
            return tem;
        }

        private bool PodeDevolverNaFila(Registro? r) => r is not null && Devolve && r.Situacao == SituacaoDoAtendimentoClinico.EmAtendimento && Pendurado(r).Count == 0;

        /// <summary>
        /// A prévia nasce com um paciente "em atendimento" só na agenda, sem o atendimento aberto (ele nascia no "Continuar"). Na
        /// produção o "Atender" sempre abre os dois juntos; aqui o atendimento nasce na leitura da fila, para o atalho do Meu dia
        /// existir como existe lá.
        /// </summary>
        private LinhaDaFilaDoConsultorio ComOEmCurso(Registro? registro, DateOnly hoje, LinhaDaFilaDoConsultorio l)
        {
            if (registro is not null || !Devolve || l.Situacao != SituacaoDoAtendimentoClinico.EmAtendimento) return l;
            var r = new Registro
            {
                Id = Guid.NewGuid(), AgendamentoId = l.AgendamentoId, PacienteId = l.PacienteId, Paciente = l.Paciente, Idade = l.Idade,
                Profissional = l.Profissional ?? "Profissional", Data = hoje, Tipo = l.Tipo, Particular = l.Particular, Convenio = l.Convenio,
                Situacao = SituacaoDoAtendimentoClinico.EmAtendimento, IniciadoEm = relogio.Agora,
            };
            if (!banco.Atendimentos.TryAdd(r.Id, r)) return l;
            Semear(l.PacienteId, l.Paciente, r.Profissional, hoje);
            return l with { AtendimentoId = r.Id, PodeDevolverAEspera = true };
        }

        private bool PodeDevolverNoAtendimento(Registro r) => Devolve && Aberto(r) && r.Data == relogio.Hoje;

        public async Task<ResultadoDaAcao> DevolverAEsperaAsync(Guid atendimentoId, CancellationToken ct = default)
        {
            if (!banco.Atendimentos.TryGetValue(atendimentoId, out var r) || !Devolve) return ResultadoDaAcao.Recusado("Este atendimento é de outro profissional: só quem atendeu devolve à espera.");
            if (!Aberto(r)) return ResultadoDaAcao.Recusado(r.Situacao == SituacaoDoAtendimentoClinico.Finalizado ? "O atendimento já foi finalizado: não volta à espera." : "O paciente já está na espera.");
            if (r.Data != relogio.Hoje) return ResultadoDaAcao.Recusado("Só o atendimento de hoje volta à espera.");
            if (Pendurado(r) is { Count: > 0 } tem) return ResultadoDaAcao.Recusado(OQueTemNoAtendimento.Frase(tem));
            r.Situacao = SituacaoDoAtendimentoClinico.Aguardando;
            r.IniciadoEm = null;
            await recepcao.DevolverAEsperaAsync(sp, r.AgendamentoId, r.ChegouPeloAtender, ct);
            r.ChegouPeloAtender = false;
            return ResultadoDaAcao.Feito($"{r.Paciente} voltou à espera");
        }
    }
}
