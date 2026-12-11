using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// A mescla de cadastros duplicados: a MESMA pessoa cadastrada duas vezes vira uma. Nada se perde nem se apaga: tudo o que
/// apontava para o cadastro que sai passa para o que fica — agendamentos, carteirinhas, contatos, declarações (recepção);
/// guias (faturamento); títulos, os movimentos deles, recorrências e regras de conciliação (financeiro) — pelos métodos de
/// transferência do domínio de cada um, que não mexem em valor, situação nem trilha. O que fica completa o que lhe falta com
/// os dados do outro; o que sai fica desativado e marcado "mesclado em". Tudo num salvamento só, com a trilha
/// (docs/decisoes/recepcao.md, "Mescla de cadastros").
/// </summary>
public sealed class ServicoDeMescla(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDeMescla
{
    public Task<Resultado<PrevisaoDaMescla>> PreverAsync(Guid ficaId, Guid saiId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.MesclarPacientes, async () =>
        {
            var (fica, sai) = await PessoasAsync(ficaId, saiId, ct).ConfigureAwait(false);
            var impedimento = await ImpedimentoAsync(fica, sai, ct).ConfigureAwait(false);
            return new PrevisaoDaMescla(fica.Id, fica.Nome, sai.Id, sai.Nome,
                await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.PacienteId == saiId), ct).ConfigureAwait(false),
                await Dados.ContarAsync(Dados.Ler<CarteirinhaDoPaciente>().Where(c => c.PacienteId == saiId), ct).ConfigureAwait(false),
                await Dados.ContarAsync(Dados.Ler<Titulo>().Where(t => t.ContraparteId == saiId), ct).ConfigureAwait(false),
                await Dados.ContarAsync(Dados.Ler<Guia>().Where(g => g.PacienteId == saiId), ct).ConfigureAwait(false),
                await Dados.ContarAsync(Dados.Ler<ContatoComPaciente>().Where(c => c.PacienteId == saiId), ct).ConfigureAwait(false),
                impedimento);
        }, ct);

    public Task<Resultado> PedirAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            var m = (motivo ?? string.Empty).Trim();
            if (m.Length == 0)
            {
                throw new RegraVioladaException("Diga por que é a mesma pessoa (por exemplo: cadastrada duas vezes, com e sem o CPF).", "motivo");
            }

            if (m.Length > 300)
            {
                throw new RegraVioladaException("O motivo passa de 300 caracteres: resuma.", "motivo");
            }

            var (fica, sai) = await PessoasAsync(ficaId, saiId, ct).ConfigureAwait(false);
            if (await Dados.ExisteAsync(Dados.Ler<Paciente>().Where(p => p.Id == saiId && p.MescladoNoId != null), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException($"O cadastro de {sai.Nome} já foi mesclado em outro.", "paciente");
            }

            var ficha = await Dados.PrimeiroAsync(Dados.Consultar<Paciente>().Where(p => p.Id == ficaId), ct).ConfigureAwait(false);
            if (ficha is null)
            {
                ficha = Paciente.Criar(fica, new FichaInformada(null, null, SexoDoPaciente.NaoInformado, null, null, null, null, null, null), Hoje, Autor, Agora);
                Dados.Adicionar(ficha);
            }

            ficha.PedirMescla(saiId, m, Autor, Agora);
            Auditar("recepcao.mescla-pedida", nameof(Paciente), ficaId, $"Pedida a mescla do cadastro de {sai.Nome} em {fica.Nome}", m);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> MesclarAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.MesclarPacientes, async () =>
        {
            var m = (motivo ?? string.Empty).Trim();
            if (m.Length == 0)
            {
                throw new RegraVioladaException("Diga por que são a mesma pessoa (por exemplo: cadastrada duas vezes, com e sem o CPF).", "motivo");
            }

            if (m.Length > 300)
            {
                throw new RegraVioladaException("O motivo passa de 300 caracteres: resuma.", "motivo");
            }

            var (fica, sai) = await PessoasAsync(ficaId, saiId, ct, paraAlterar: true).ConfigureAwait(false);
            if (await ImpedimentoAsync(fica, sai, ct).ConfigureAwait(false) is { } impedimento)
            {
                throw new RegraVioladaException(impedimento, "paciente");
            }

            var contagem = new Dictionary<string, int>(StringComparer.Ordinal);
            void Contar(string oQue, int n)
            {
                if (n > 0)
                {
                    contagem[oQue] = n;
                }
            }

            // Recepção.
            var agendamentos = await Dados.ListarAsync(Dados.Consultar<Agendamento>().Where(a => a.PacienteId == saiId), ct).ConfigureAwait(false);
            agendamentos.ForEach(a => a.TransferirPaciente(ficaId));
            Contar("agendamentos", agendamentos.Count);
            var contatos = await Dados.ListarAsync(Dados.Consultar<ContatoComPaciente>().Where(c => c.PacienteId == saiId), ct).ConfigureAwait(false);
            contatos.ForEach(c => c.TransferirPaciente(ficaId));
            Contar("contatos", contatos.Count);
            var recados = await Dados.ListarAsync(Dados.Consultar<Recado>().Where(r => r.PacienteId == saiId), ct).ConfigureAwait(false);
            recados.ForEach(r => r.TransferirPaciente(ficaId));
            Contar("recados", recados.Count);
            var retornos = await Dados.ListarAsync(Dados.Consultar<RetornoDevido>().Where(r => r.PacienteId == saiId), ct).ConfigureAwait(false);
            retornos.ForEach(r => r.TransferirPaciente(ficaId));
            Contar("retornos devidos", retornos.Count);
            var documentos = await Dados.ListarAsync(Dados.Consultar<DocumentoParaEntregar>().Where(d => d.PacienteId == saiId), ct).ConfigureAwait(false);
            documentos.ForEach(d => d.TransferirPaciente(ficaId));
            Contar("documentos", documentos.Count);
            var declaracoes = await Dados.ListarAsync(Dados.Consultar<DeclaracaoEmitida>().Where(d => d.PacienteId == saiId), ct).ConfigureAwait(false);
            declaracoes.ForEach(d => d.TransferirPaciente(ficaId));
            Contar("declarações", declaracoes.Count);

            // Retenção: os convites e as dispensas passam; o "não receber mais" do que sai vale para o que fica (a pessoa é uma só:
            // o pedido dela não se perde na mescla). O aceite do convite não passa: se o que fica não tem, a recepção pergunta.
            var convites = await Dados.ListarAsync(Dados.Consultar<ConviteDeRetencao>().Where(c => c.PacienteId == saiId), ct).ConfigureAwait(false);
            convites.ForEach(c => c.TransferirPaciente(ficaId));
            Contar("convites de retenção", convites.Count);
            var dispensas = await Dados.ListarAsync(Dados.Consultar<DispensaDaRetencao>().Where(d => d.PacienteId == saiId), ct).ConfigureAwait(false);
            dispensas.ForEach(d => d.TransferirPaciente(ficaId));
            if (await Dados.PrimeiroAsync(Dados.Ler<PreferenciaDeRetencao>().Where(p => p.Id == saiId && p.NaoRecebe), ct).ConfigureAwait(false) is { MotivoDeNaoReceber: { } motivoRet } naoRecebe)
            {
                var doQueFicaRet = await Dados.PrimeiroAsync(Dados.Consultar<PreferenciaDeRetencao>().Where(p => p.Id == ficaId), ct).ConfigureAwait(false);
                if (doQueFicaRet is null)
                {
                    doQueFicaRet = PreferenciaDeRetencao.Nova(ficaId);
                    Dados.Adicionar(doQueFicaRet);
                }

                doQueFicaRet.NaoReceberMais(motivoRet, naoRecebe.ObservacaoDeNaoReceber ?? (motivoRet == MotivoDeNaoReceber.Outro ? "Veio do cadastro mesclado." : null), Autor, Agora);
            }

            // Carteirinhas: a mesma carteirinha (convênio e número) nos dois cadastros fica só a do que fica; a repetida se desativa
            // e permanece no que sai, como histórico (o índice não deixa duas iguais na mesma pessoa).
            var doQueFica = await Dados.ListarAsync(Dados.Ler<CarteirinhaDoPaciente>().Where(c => c.PacienteId == ficaId).Select(c => new { c.ConvenioId, c.Numero }), ct).ConfigureAwait(false);
            var carteirinhas = await Dados.ListarAsync(Dados.Consultar<CarteirinhaDoPaciente>().Where(c => c.PacienteId == saiId), ct).ConfigureAwait(false);
            foreach (var c in carteirinhas)
            {
                if (doQueFica.Any(x => x.ConvenioId == c.ConvenioId && x.Numero == c.Numero))
                {
                    if (c.Ativa)
                    {
                        c.Desativar();
                    }
                }
                else
                {
                    c.TransferirPaciente(ficaId);
                }
            }

            Contar("carteirinhas", carteirinhas.Count);

            // Faturamento: a guia passa para o cadastro que fica (o nome que foi na guia não muda: é o que a operadora recebeu).
            var guias = await Dados.ListarAsync(Dados.Consultar<Guia>().Where(g => g.PacienteId == saiId), ct).ConfigureAwait(false);
            guias.ForEach(g => g.TransferirPaciente(ficaId));
            Contar("guias", guias.Count);

            // Financeiro: títulos e os movimentos deles, recorrências e regras de conciliação. Valor, situação e trilha ficam como estão.
            var titulos = await Dados.ListarAsync(Dados.Consultar<Titulo>().Where(t => t.ContraparteId == saiId), ct).ConfigureAwait(false);
            titulos.ForEach(t => t.TransferirContraparte(ficaId));
            Contar("títulos", titulos.Count);
            var movimentos = await Dados.ListarAsync(Dados.Consultar<Movimento>().Where(x => x.ContraparteId == saiId), ct).ConfigureAwait(false);
            movimentos.ForEach(x => x.TransferirContraparte(ficaId));
            Contar("movimentos", movimentos.Count);
            var recorrencias = await Dados.ListarAsync(Dados.Consultar<Recorrencia>().Where(r => r.ContraparteId == saiId), ct).ConfigureAwait(false);
            recorrencias.ForEach(r => r.TransferirContraparte(ficaId));
            Contar("recorrências", recorrencias.Count);
            var regras = await Dados.ListarAsync(Dados.Consultar<RegraDeConciliacao>().Where(r => r.ContraparteId == saiId), ct).ConfigureAwait(false);
            regras.ForEach(r => r.TransferirContraparte(ficaId));
            Contar("regras de conciliação", regras.Count);

            // O que fica completa o que lhe falta com os dados do outro (nunca sobrescreve o que já tem).
            var fichaFica = await Dados.PrimeiroAsync(Dados.Consultar<Paciente>().Where(p => p.Id == ficaId), ct).ConfigureAwait(false);
            var fichaSai = await Dados.PrimeiroAsync(Dados.Consultar<Paciente>().Where(p => p.Id == saiId), ct).ConfigureAwait(false);
            fica.DefinirContato(fica.Email ?? sai.Email, fica.Telefone ?? sai.Telefone, fica.Endereco ?? sai.Endereco);
            if (fica.Documento is null && sai.Documento is { } cpf)
            {
                // O CPF sai do cadastro desativado antes de ir para o que fica (um CPF, uma pessoa).
                sai.DefinirIdentificacao(sai.Nome, sai.NomeFantasia, null);
                fica.DefinirIdentificacao(fica.Nome, fica.NomeFantasia, cpf);
            }

            var completa = Completar(fichaFica, fichaSai);
            if (fichaFica is null)
            {
                Dados.Adicionar(Paciente.Criar(fica, completa, Hoje, Autor, Agora));
            }
            else
            {
                fichaFica.Alterar(completa, Hoje, Autor, Agora);
            }

            if (fichaSai is null)
            {
                fichaSai = Paciente.Criar(sai, new FichaInformada(null, null, SexoDoPaciente.NaoInformado, null, null, null, null, null, null), Hoje, Autor, Agora);
                Dados.Adicionar(fichaSai);
            }

            fichaSai.MarcarMesclado(ficaId, Autor, Agora);
            fichaSai.EncerrarPedidoDeMescla();
            fichaFica?.EncerrarPedidoDeMescla();
            sai.Desativar();
            // Segurança (decisão do dono, 19/11): quem sai perde o portal no mesmo salvamento; o que fica não herda a senha dele.
            var portalDesligado = await CDML.Aplicacao.Portal.PortalSaiComOCadastro.DesligarAsync(Dados, saiId, ct).ConfigureAwait(false);
            var levado = contagem.Count == 0 ? "nada mais ligado a ele" : string.Join(", ", contagem.Select(kv => $"{kv.Value} {kv.Key}"));
            Auditar("paciente.mesclado", nameof(Paciente), ficaId, $"Cadastro de {sai.Nome} mesclado em {fica.Nome}: {levado}", m);
            Auditar("paciente.mesclado-em", nameof(Paciente), saiId, $"Este cadastro foi mesclado em {fica.Nome} e desativado{(portalDesligado ? "; o acesso ao portal foi desligado" : string.Empty)}", m);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private async Task<(Contraparte Fica, Contraparte Sai)> PessoasAsync(Guid ficaId, Guid saiId, CancellationToken ct, bool paraAlterar = false)
    {
        if (ficaId == saiId)
        {
            throw new RegraVioladaException("Escolha dois cadastros diferentes.", "paciente");
        }

        var q = paraAlterar ? Dados.Consultar<Contraparte>() : Dados.Ler<Contraparte>();
        var fica = await ObterAsync(q.Where(c => c.Id == ficaId && c.Tipo == TipoDeContraparte.Paciente), "O cadastro que fica não foi encontrado: recarregue a tela.", "paciente", ct).ConfigureAwait(false);
        var sai = await ObterAsync(q.Where(c => c.Id == saiId && c.Tipo == TipoDeContraparte.Paciente), "O cadastro que sai não foi encontrado: recarregue a tela.", "paciente", ct).ConfigureAwait(false);
        return (fica, sai);
    }

    /// <summary>O que impede a mescla, em português de clínica (nulo: pode).</summary>
    private async Task<string?> ImpedimentoAsync(Contraparte fica, Contraparte sai, CancellationToken ct)
    {
        if (!fica.Ativa)
        {
            return $"O cadastro de {fica.Nome} está desativado: escolha o cadastro ativo para ficar.";
        }

        if (await Dados.ExisteAsync(Dados.Ler<Paciente>().Where(p => p.Id == sai.Id && p.MescladoNoId != null), ct).ConfigureAwait(false))
        {
            return $"O cadastro de {sai.Nome} já foi mesclado em outro.";
        }

        if (fica.Documento is { } a && sai.Documento is { } b && a != b)
        {
            return "Os dois cadastros têm CPFs diferentes: não são a mesma pessoa. Corrija o CPF errado antes de mesclar.";
        }

        var fichas = await Dados.ListarAsync(Dados.Ler<Paciente>().Where(p => p.Id == fica.Id || p.Id == sai.Id).Select(p => new { p.Id, p.DataDeNascimento }), ct).ConfigureAwait(false);
        var n1 = fichas.FirstOrDefault(f => f.Id == fica.Id)?.DataDeNascimento;
        var n2 = fichas.FirstOrDefault(f => f.Id == sai.Id)?.DataDeNascimento;
        if (n1 is { } d1 && n2 is { } d2 && d1 != d2)
        {
            return $"As datas de nascimento são diferentes ({d1:dd/MM/yyyy} e {d2:dd/MM/yyyy}): confira se é a mesma pessoa e corrija a ficha errada antes.";
        }

        var hoje = Hoje;
        if (await Dados.ExisteAsync(Dados.Ler<Agendamento>().Where(x => x.PacienteId == sai.Id && x.Data == hoje
                && (x.Situacao == SituacaoDoAgendamento.Chegou || x.Situacao == SituacaoDoAgendamento.EmAtendimento)), ct).ConfigureAwait(false))
        {
            return $"{sai.Nome} está na clínica agora: mescle depois do atendimento.";
        }

        return null;
    }

    /// <summary>A ficha que fica, completada com o que só o outro tem (o que fica nunca é sobrescrito).</summary>
    private static FichaInformada Completar(Paciente? fica, Paciente? sai) => new(
        fica?.NomeSocial ?? sai?.NomeSocial,
        fica?.DataDeNascimento ?? sai?.DataDeNascimento,
        fica is { Sexo: not SexoDoPaciente.NaoInformado } ? fica.Sexo : sai?.Sexo ?? SexoDoPaciente.NaoInformado,
        fica?.TelefoneSecundario ?? sai?.TelefoneSecundario,
        fica?.ResponsavelNome ?? sai?.ResponsavelNome,
        fica?.ResponsavelParentesco ?? sai?.ResponsavelParentesco,
        fica?.ResponsavelTelefone ?? sai?.ResponsavelTelefone,
        fica?.ResponsavelCpf ?? sai?.ResponsavelCpf,
        Juntar(fica?.ObservacaoAdministrativa, sai?.ObservacaoAdministrativa));

    private static string? Juntar(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(b) || a == b)
        {
            return a;
        }

        if (string.IsNullOrWhiteSpace(a))
        {
            return b;
        }

        var junto = $"{a} · {b}";
        return junto.Length > Paciente.ObservacaoMaxima ? a : junto;
    }
}
