using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Equipe;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>Uma conversa na lista do chat, como quem lê vê. <paramref name="SoLeitura"/>: a dos recados antigos.</summary>
public sealed record ConversaDoChat(Guid Id, TipoDeConversa Tipo, string Titulo, IReadOnlyList<string> Membros, string? Ultima, string? UltimaDe,
    DateTimeOffset UltimaEm, int NaoLidas, bool SoLeitura);

/// <summary>Uma mensagem como quem lê vê. <paramref name="LidaPorTodos"/>: os outros membros já leram até ela (só nas minhas).</summary>
public sealed record MensagemNoChat(Guid Id, string Autor, string Texto, DateTimeOffset EnviadaEm, bool Minha, bool LidaPorTodos);

public sealed record ConversaAberta(ConversaDoChat Conversa, IReadOnlyList<MensagemNoChat> Mensagens);

/// <summary>O que o envio mudou: a mensagem e quem precisa ser avisado na hora (os membros).</summary>
public sealed record EnvioNoChat(Guid ConversaId, Guid MensagemId, IReadOnlyList<Guid> Membros);

public interface IServicoDoChat
{
    Task<IReadOnlyList<PessoaDaEquipe>> PessoasAsync(CancellationToken ct = default);

    Task<IReadOnlyList<ConversaDoChat>> ConversasAsync(CancellationToken ct = default);

    /// <summary>Abre e marca como lida até a última. Nulo se não existe ou se a pessoa não é membro.</summary>
    Task<ConversaAberta?> AbrirAsync(Guid conversaId, CancellationToken ct = default);

    /// <summary>A conversa privada com a pessoa (a que já existe, ou uma nova). Campo: com.</summary>
    Task<Resultado<Guid>> ConversaComAsync(Guid usuarioId, CancellationToken ct = default);

    /// <summary>Campos: nome, membros.</summary>
    Task<Resultado<EnvioNoChat>> CriarGrupoAsync(string? nome, IReadOnlyList<Guid> membros, CancellationToken ct = default);

    /// <summary>Campo: texto.</summary>
    Task<Resultado<EnvioNoChat>> EnviarAsync(Guid conversaId, string? texto, CancellationToken ct = default);

    /// <summary>Quantas mensagens dos outros a pessoa ainda não leu, somando as conversas (o número do ícone).</summary>
    Task<int> NaoLidasAsync(CancellationToken ct = default);
}

/// <summary>
/// O chat da equipe (dono, 21/11/2026: no lugar dos Recados). Conversa privada (duas pessoas) e grupo (nome e membros); quem
/// fala com quem: toda a equipe com a permissão "ler os da equipe" (a TV da sala de espera não tem). Só os membros leem e
/// escrevem numa conversa. Chat interno: sem paciente. Os recados internos antigos aparecem como a conversa só de leitura
/// "Recados (antes do chat)", com os que eram para a pessoa ou dela (nada se perde e nada se copia). As leituras são em
/// sequência no mesmo contexto (nada de leituras em paralelo).
/// </summary>
public sealed class ServicoDoChat(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDoChat
{
    /// <summary>O id fixo da conversa dos recados antigos (só leitura).</summary>
    public static readonly Guid RecadosAntigos = Guid.Parse("0c4a7000-0000-0000-0000-00000000ec0d");

    public const string TituloDosRecadosAntigos = "Recados (antes do chat)";

    private const string Permissao = PermissoesDasPendencias.LerDaEquipe;

    public async Task<IReadOnlyList<PessoaDaEquipe>> PessoasAsync(CancellationToken ct = default)
    {
        ExigirLeitura(Permissao);
        var eu = Usuario.Id;
        return await Dados.ListarAsync(Dados.Ler<Usuario>().Where(u => u.Ativo && u.Id != eu).OrderBy(u => u.Nome)
            .Select(u => new PessoaDaEquipe(u.Id, u.Nome)), ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ConversaDoChat>> ConversasAsync(CancellationToken ct = default)
    {
        if (Usuario.Id is not { } eu || !Usuario.Pode(Permissao)) return [];
        var minhas = await Dados.ListarAsync(Dados.Ler<MembroDaConversa>().Where(m => m.UsuarioId == eu), ct).ConfigureAwait(false);
        var ids = minhas.Select(m => m.ConversaId).ToList();
        var conversas = await Dados.ListarAsync(Dados.Ler<Conversa>().Where(c => ids.Contains(c.Id)), ct).ConfigureAwait(false);
        var membros = await Dados.ListarAsync(Dados.Ler<MembroDaConversa>().Where(m => ids.Contains(m.ConversaId)), ct).ConfigureAwait(false);
        var mensagens = await Dados.ListarAsync(Dados.Ler<MensagemDoChat>().Where(m => ids.Contains(m.ConversaId)), ct).ConfigureAwait(false);

        var lista = conversas.Select(c =>
        {
            var meu = minhas.First(m => m.ConversaId == c.Id);
            var daConversa = mensagens.Where(m => m.ConversaId == c.Id).OrderBy(m => m.EnviadaEm).ToList();
            var ultima = daConversa.LastOrDefault();
            var naoLidas = daConversa.Count(m => m.AutorId != eu && (meu.LidaAte is null || m.EnviadaEm > meu.LidaAte));
            return Resumo(c, membros.Where(m => m.ConversaId == c.Id).ToList(), eu, ultima, naoLidas);
        }).ToList();

        if (await RecadosAntigosAsync(eu, ct).ConfigureAwait(false) is { Count: > 0 } antigos)
        {
            var u = antigos[0];
            lista.Add(new ConversaDoChat(RecadosAntigos, TipoDeConversa.Grupo, TituloDosRecadosAntigos, [], u.Assunto, u.DeNome, u.EnviadoEm, 0, true));
        }

        return lista.OrderByDescending(c => c.NaoLidas > 0).ThenByDescending(c => c.UltimaEm).ToList();
    }

    public async Task<ConversaAberta?> AbrirAsync(Guid conversaId, CancellationToken ct = default)
    {
        if (Usuario.Id is not { } eu || !Usuario.Pode(Permissao)) return null;
        if (conversaId == RecadosAntigos)
        {
            var antigos = await RecadosAntigosAsync(eu, ct).ConfigureAwait(false);
            if (antigos.Count == 0) return null;
            var msgs = antigos.OrderBy(r => r.EnviadoEm).Select(r => new MensagemNoChat(r.Id, r.DeNome,
                $"{(r.Urgente ? "Urgente · " : null)}{(r.ParaTodos ? "Para todos · " : null)}{r.Assunto}{(string.IsNullOrWhiteSpace(r.Texto) ? null : "\n" + r.Texto)}",
                r.EnviadoEm, r.DeId == eu, false)).ToList();
            return new ConversaAberta(new ConversaDoChat(RecadosAntigos, TipoDeConversa.Grupo, TituloDosRecadosAntigos, [], null, null, antigos[0].EnviadoEm, 0, true), msgs);
        }

        var meu = await Dados.PrimeiroAsync(Dados.Consultar<MembroDaConversa>().Where(m => m.ConversaId == conversaId && m.UsuarioId == eu), ct).ConfigureAwait(false);
        if (meu is null) return null;
        var conversa = await Dados.PrimeiroAsync(Dados.Ler<Conversa>().Where(c => c.Id == conversaId), ct).ConfigureAwait(false);
        if (conversa is null) return null;
        var membros = await Dados.ListarAsync(Dados.Ler<MembroDaConversa>().Where(m => m.ConversaId == conversaId), ct).ConfigureAwait(false);
        var mensagens = await Dados.ListarAsync(Dados.Ler<MensagemDoChat>().Where(m => m.ConversaId == conversaId).OrderBy(m => m.EnviadaEm), ct).ConfigureAwait(false);

        // Abrir é ler: até a última mensagem.
        if (mensagens.LastOrDefault() is { } ultima && (meu.LidaAte is null || ultima.EnviadaEm > meu.LidaAte))
        {
            meu.LerAte(ultima.EnviadaEm);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }

        var outros = membros.Where(m => m.UsuarioId != eu).ToList();
        var lidas = mensagens.Select(m => new MensagemNoChat(m.Id, m.AutorNome, m.Texto, m.EnviadaEm, m.AutorId == eu,
            m.AutorId == eu && outros.Count > 0 && outros.All(o => o.LidaAte is { } l && l >= m.EnviadaEm))).ToList();
        return new ConversaAberta(Resumo(conversa, membros, eu, mensagens.LastOrDefault(), 0), lidas);
    }

    public Task<Resultado<Guid>> ConversaComAsync(Guid usuarioId, CancellationToken ct = default) =>
        ExecutarAsync(Permissao, async () =>
        {
            var eu = Usuario.Id ?? throw new RegraVioladaException("Entre no sistema para conversar.", "com");
            if (usuarioId == eu) throw new RegraVioladaException("Escolha outra pessoa da equipe.", "com");
            var outro = await Dados.PrimeiroAsync(Dados.Ler<Usuario>().Where(u => u.Id == usuarioId && u.Ativo), ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Essa pessoa não está mais ativa no sistema: escolha outra.", "com");

            // A privada que já existe entre as duas pessoas (uma só por par).
            var minhas = await Dados.ListarAsync(Dados.Ler<MembroDaConversa>().Where(m => m.UsuarioId == eu).Select(m => m.ConversaId), ct).ConfigureAwait(false);
            var dele = await Dados.ListarAsync(Dados.Ler<MembroDaConversa>().Where(m => m.UsuarioId == usuarioId && minhas.Contains(m.ConversaId)).Select(m => m.ConversaId), ct).ConfigureAwait(false);
            var existente = await Dados.PrimeiroAsync(Dados.Ler<Conversa>().Where(c => dele.Contains(c.Id) && c.Tipo == TipoDeConversa.Privada), ct).ConfigureAwait(false);
            if (existente is not null) return existente.Id;

            var conversa = Conversa.Privada(Autor, Agora);
            Dados.Adicionar(conversa);
            Dados.Adicionar(MembroDaConversa.Entrar(conversa.Id, eu, Autor.Nome, Agora));
            Dados.Adicionar(MembroDaConversa.Entrar(conversa.Id, outro.Id, outro.Nome, Agora));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return conversa.Id;
        }, ct);

    public Task<Resultado<EnvioNoChat>> CriarGrupoAsync(string? nome, IReadOnlyList<Guid> membros, CancellationToken ct = default) =>
        ExecutarAsync(Permissao, async () =>
        {
            ArgumentNullException.ThrowIfNull(membros);
            var eu = Usuario.Id ?? throw new RegraVioladaException("Entre no sistema para conversar.", "membros");
            var escolhidos = membros.Where(m => m != eu).Distinct().ToList();
            var pessoas = await Dados.ListarAsync(Dados.Ler<Usuario>().Where(u => escolhidos.Contains(u.Id) && u.Ativo), ct).ConfigureAwait(false);
            var conversa = Conversa.Grupo(nome, pessoas.Count, Autor, Agora);
            Dados.Adicionar(conversa);
            Dados.Adicionar(MembroDaConversa.Entrar(conversa.Id, eu, Autor.Nome, Agora));
            foreach (var p in pessoas) Dados.Adicionar(MembroDaConversa.Entrar(conversa.Id, p.Id, p.Nome, Agora));
            Auditar("chat.grupo-criado", nameof(Conversa), conversa.Id, $"Grupo \"{conversa.Nome}\" com {pessoas.Count + 1} pessoas");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new EnvioNoChat(conversa.Id, Guid.Empty, [eu, .. pessoas.Select(p => p.Id)]);
        }, ct);

    public Task<Resultado<EnvioNoChat>> EnviarAsync(Guid conversaId, string? texto, CancellationToken ct = default) =>
        ExecutarAsync(Permissao, async () =>
        {
            var eu = Usuario.Id ?? throw new RegraVioladaException("Entre no sistema para conversar.", "texto");
            if (conversaId == RecadosAntigos) throw new RegraVioladaException("Os recados antigos são só para ler: escreva numa conversa.", "texto");
            var meu = await Dados.PrimeiroAsync(Dados.Consultar<MembroDaConversa>().Where(m => m.ConversaId == conversaId && m.UsuarioId == eu), ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Você não está nesta conversa.", "texto");
            var conversa = await Dados.PrimeiroAsync(Dados.Consultar<Conversa>().Where(c => c.Id == conversaId), ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("A conversa não existe mais.", "texto");
            var mensagem = MensagemDoChat.Enviar(conversaId, texto, Autor, Agora);
            Dados.Adicionar(mensagem);
            conversa.Tocar(mensagem.EnviadaEm);
            meu.LerAte(mensagem.EnviadaEm);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            var membros = await Dados.ListarAsync(Dados.Ler<MembroDaConversa>().Where(m => m.ConversaId == conversaId).Select(m => m.UsuarioId), ct).ConfigureAwait(false);
            return new EnvioNoChat(conversaId, mensagem.Id, membros);
        }, ct);

    public async Task<int> NaoLidasAsync(CancellationToken ct = default)
    {
        if (Usuario.Id is not { } eu || !Usuario.Pode(Permissao)) return 0;
        var minhas = await Dados.ListarAsync(Dados.Ler<MembroDaConversa>().Where(m => m.UsuarioId == eu), ct).ConfigureAwait(false);
        if (minhas.Count == 0) return 0;
        var ids = minhas.Select(m => m.ConversaId).ToList();
        var mensagens = await Dados.ListarAsync(Dados.Ler<MensagemDoChat>().Where(m => ids.Contains(m.ConversaId) && m.AutorId != eu)
            .Select(m => new { m.ConversaId, m.EnviadaEm }), ct).ConfigureAwait(false);
        return mensagens.Count(m => minhas.First(x => x.ConversaId == m.ConversaId).LidaAte is not { } l || m.EnviadaEm > l);
    }

    private static ConversaDoChat Resumo(Conversa c, IReadOnlyList<MembroDaConversa> membros, Guid eu, MensagemDoChat? ultima, int naoLidas)
    {
        var outros = membros.Where(m => m.UsuarioId != eu).Select(m => m.Nome).OrderBy(n => n).ToList();
        var titulo = c.Tipo == TipoDeConversa.Grupo ? c.Nome ?? "Grupo" : outros.FirstOrDefault() ?? "Conversa";
        return new ConversaDoChat(c.Id, c.Tipo, titulo, outros, ultima?.Texto, ultima?.AutorNome, ultima?.EnviadaEm ?? c.UltimaEm, naoLidas, false);
    }

    /// <summary>Os recados internos que eram para a pessoa (ou para todos) ou dela, do mais novo ao mais velho.</summary>
    private Task<List<RecadoInterno>> RecadosAntigosAsync(Guid eu, CancellationToken ct) =>
        Dados.ListarAsync(Dados.Ler<RecadoInterno>().Where(r => r.ParaTodos || r.ParaUsuarioId == eu || r.DeId == eu).OrderByDescending(r => r.EnviadoEm), ct);
}
