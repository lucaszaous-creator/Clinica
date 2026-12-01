using Clinica.Crm.Contracts;

namespace Clinica.Application.Servicos;

/// <summary>
/// O ENVIO NA HORA (dez/2026, pedido do dono): a resposta da Recepção leva 1,1 a 1,7 s no CRM (ele espera a Meta), e o
/// balão só aparecia depois disso. Agora o balão nasce NA HORA, com o relógio ("Enviando", o mesmo estado do semdor-crm
/// #73/#74 e da <see cref="ConversasNaTela.Tick"/>), e vira ✓/✓✓ quando a conversa devolvida pelo CRM e os webhooks da
/// Meta chegam — a do CRM substitui a local pelo MESMO <c>Id</c> (o <c>IdDoEnvio</c> do rascunho). Se a falha for de
/// verdade, o balão fica "failed" com o texto: o "! Não enviada · Reenviar" manda de novo com o MESMO Id, e o CRM devolve
/// a mensagem que já existe em vez de criar outra (Reserve idempotente) — nunca duplica.
/// </summary>
public static class EnvioNaHora
{
    /// <summary>O balão local, de saída, com o relógio. Mesmo Id do envio, para a do CRM o substituir.</summary>
    public static AppMessage Local(string id, string texto, string? citada, string? quem, DateTimeOffset agora)
        => new(id, "out", texto.Trim(), "TEXT", quem, agora, "sending", ReplyToId: citada);

    /// <summary>A falha de verdade (o CRM recusou ou não respondeu): o balão fica com o texto e o "Reenviar".</summary>
    public static AppMessage Falhou(AppMessage m, string erro) => m with { Status = "failed", Error = erro };

    /// <summary>
    /// A conversa lida (do CRM) com os balões locais que ela ainda não tem: o que o CRM já devolveu (mesmo Id) vence, os
    /// outros ficam no fim, na ordem em que foram enviados. Sem pendentes, a própria conversa (sem cópia).
    /// </summary>
    public static AppConversation Juntar(AppConversation lida, IReadOnlyCollection<AppMessage> pendentes)
    {
        if (pendentes.Count == 0) return lida;
        var ja = lida.Messages.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
        var faltam = pendentes.Where(p => !ja.Contains(p.Id)).OrderBy(p => p.At).ToArray();
        return faltam.Length == 0 ? lida : lida with { Messages = [.. lida.Messages, .. faltam] };
    }

    /// <summary>Os pendentes que o CRM ainda não devolveu (o resto sai da lista: a do CRM já está na conversa).</summary>
    public static IReadOnlyList<AppMessage> AindaPendentes(AppConversation lida, IEnumerable<AppMessage> pendentes)
    {
        var ja = lida.Messages.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
        return pendentes.Where(p => !ja.Contains(p.Id)).ToList();
    }
}
