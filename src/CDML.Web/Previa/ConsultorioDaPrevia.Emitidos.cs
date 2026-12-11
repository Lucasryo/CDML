using System.Text.RegularExpressions;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;

namespace CDML.Web.Previa;

/// <summary>
/// v118 na prévia: a aba "Documentos emitidos" sobre os documentos emitidos nesta prévia (em memória, dados fictícios), com a mesma
/// regra de quem vê (<see cref="ConsultasDosEmitidos"/>): Master, Gerente e Recepção com a permissão veem todos; o profissional, os
/// que ele assina. A receita de controle especial só imprime para quem lê o prontuário.
/// </summary>
public sealed partial class ConsultorioDaPrevia
{
    private sealed partial class Docs
    {
        private bool VeTodosOsEmitidos =>
            usuario.Pode(PermissoesDoConsultorio.VerTodos) || usuario.Pode(PermissoesDoConsultorio.VerEImprimirDocumentos);

        private IEnumerable<DocumentoClinicoNaTela>? EmitidosVisiveis()
        {
            if (VeTodosOsEmitidos) return banco.Documentos.Values.Select(d => d.Dados);
            if (!Atende) return null;
            return banco.Documentos.Values.Select(d => d.Dados).Where(d => d.ProfissionalId is null || d.ProfissionalId == ProfissionalDaPrevia);
        }

        private async Task<bool> ImprimeAsync(DocumentoClinicoNaTela d, CancellationToken ct) =>
            RotulosDosDocumentos.ParaCentral(d.Tipo) != TipoNaCentral.ReceitaDeControleEspecial || await LeAsync(ct);

        public async Task<EmitidosNaTela> EmitidosAsync(FiltroDeEmitidos filtro, CancellationToken ct = default)
        {
            var vazio = new EmitidosNaTela(new Pagina<LinhaDeEmitido>([], 0, 1, filtro.TamanhoDaPagina), false, []);
            if (EmitidosVisiveis() is not { } visiveis) return vazio;
            var q = visiveis.Where(d => d.EmitidoEm.ToOffset(relogio.Agora.Offset).Date is var dia
                && DateOnly.FromDateTime(dia) >= filtro.De && DateOnly.FromDateTime(dia) <= filtro.Ate);
            if (filtro.Tipo is { } tipo) q = q.Where(d => RotulosDosDocumentos.ParaCentral(d.Tipo) == tipo);
            if (VeTodosOsEmitidos && filtro.ProfissionalId is { } p) q = q.Where(d => d.ProfissionalId == p);
            if (!string.IsNullOrWhiteSpace(filtro.Paciente))
            {
                foreach (var palavra in filtro.Paciente.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5))
                {
                    var padrao = BuscaSemAcento.Padrao(palavra);
                    q = q.Where(d => Regex.IsMatch(d.Paciente, padrao, RegexOptions.IgnoreCase));
                }
            }

            var todos = q.OrderByDescending(d => d.EmitidoEm).ThenBy(d => d.Id).ToList();
            var pagina = Math.Max(1, filtro.Pagina);
            var clinico = sp.GetRequiredService<ClinicoDaPrevia>();
            var corrige = sp.GetRequiredService<IDocumentosProfissionais>() as DocumentosProfissionaisDaPrevia;
            var linhas = new List<LinhaDeEmitido>();
            foreach (var d in todos.Skip((pagina - 1) * filtro.TamanhoDaPagina).Take(filtro.TamanhoDaPagina))
            {
                linhas.Add(new LinhaDeEmitido(d.Id, RotulosDosDocumentos.ParaCentral(d.Tipo), d.Titulo, d.NumeroNaCentral ?? d.Codigo, d.Id,
                    banco.Documentos.TryGetValue(d.Id, out var g) ? g.PacienteId : Guid.Empty, d.Paciente, d.Profissional, null, d.EmitidoEm,
                    clinico.CanceladoNaPrevia(d.Id) ? SituacaoNaCentral.Cancelado : SituacaoNaCentral.Valido, await ImprimeAsync(d, ct),
                    Corrige: RotulosDosDocumentos.ParaCentral(d.Tipo) != TipoNaCentral.DeclaracaoDeComparecimento && corrige?.PodeCorrigirNaPrevia(d) == true,
                    AtendimentoId: d.AtendimentoId));
            }

            var profissionais = VeTodosOsEmitidos
                ? new List<OpcaoDeLista> { new(ProfissionalDaPrevia, "Dra. Lívia Moraes"), new(ColegaDaPrevia, NomeDoColegaDaPrevia) }
                : new List<OpcaoDeLista>();
            return new EmitidosNaTela(new Pagina<LinhaDeEmitido>(linhas, todos.Count, pagina, filtro.TamanhoDaPagina), VeTodosOsEmitidos, profissionais);
        }

        public async Task<FolhaDoEmitido?> FolhaDoEmitidoAsync(Guid id, CancellationToken ct = default)
        {
            if (EmitidosVisiveis()?.FirstOrDefault(d => d.Id == id) is not { } d) return null;
            var corpo = string.Join("\n\n", new[] { d.Especialidade is null ? null : $"Para: {d.Especialidade}", d.Texto, d.Cid is null ? null : $"CID {d.Cid}" }
                .OfType<string>().Concat(CentralDeDocumentos.Numerados(d.Itens)));
            return new FolhaDoEmitido(d.Id, RotulosDosDocumentos.ParaCentral(d.Tipo), d.Titulo, d.NumeroNaCentral ?? d.Codigo, d.CodigoDeConferencia ?? d.Codigo, d.Paciente, corpo,
                d.Profissional, d.ProfissionalId ?? ProfissionalDaPrevia, d.Conselho, d.Especialidade ?? EspecialidadeDaPrevia, d.Data, SituacaoNaCentral.Valido,
                await ImprimeAsync(d, ct), d.DadosDoPaciente);
        }

        public async Task<bool> RegistrarImpressaoDoEmitidoAsync(Guid id, CancellationToken ct = default) =>
            EmitidosVisiveis()?.FirstOrDefault(d => d.Id == id) is { } d && await ImprimeAsync(d, ct);
    }
}
