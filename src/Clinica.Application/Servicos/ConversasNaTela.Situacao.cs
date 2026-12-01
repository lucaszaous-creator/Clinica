using Clinica.Crm.Contracts;

namespace Clinica.Application.Servicos;

/// <summary>A aba da lista de conversas (dez/2026, opção A aprovada pelo dono): o que falta atender, o resolvido e a janela fechada.</summary>
public enum SituacaoDaConversa { AAtender, Resolvidas, JanelaFechada }

/// <summary>Os números das três abas.</summary>
public sealed record ContagemDaSituacao(int AAtender, int Resolvidas, int JanelaFechada);

/// <summary>
/// "RESOLVIDO / NÃO RESOLVIDO" NOS APPS (dez/2026, a mesma regra do CRM, semdor-crm #73). A situação vem do CRM
/// (<c>InboxState</c>); num CRM antigo, sem ela, a tela calcula a mesma regra: marcada como resolvida (<c>ResolvedAt</c>),
/// senão janela fechada no WhatsApp com 24 h sem mensagem do paciente, senão a atender. A janela fechada não se marca:
/// abre e fecha sozinha com as mensagens do paciente.
/// </summary>
public static partial class ConversasNaTela
{
    public const string AgendadoNoCrm = "scheduled";

    /// <summary>A situação da linha da lista.</summary>
    public static SituacaoDaConversa Situacao(AppConversationSummary c, DateTimeOffset agora)
        => Situacao(c.InboxState, c.ResolvedAt, c.Channel, c.LastIncoming, agora);

    /// <summary>A situação da conversa aberta.</summary>
    public static SituacaoDaConversa Situacao(AppConversation c, DateTimeOffset agora)
        => Situacao(c.InboxState, c.ResolvedAt, c.Channel, c.LastIncoming, agora);

    private static SituacaoDaConversa Situacao(string? doCrm, DateTimeOffset? resolvidaEm, string? canal, DateTimeOffset ultimaDoPaciente, DateTimeOffset agora)
        => doCrm switch
        {
            "resolved" => SituacaoDaConversa.Resolvidas,
            "window-closed" => SituacaoDaConversa.JanelaFechada,
            "attend" => SituacaoDaConversa.AAtender,
            _ => resolvidaEm is not null ? SituacaoDaConversa.Resolvidas
                : !string.Equals(canal, "sms", StringComparison.OrdinalIgnoreCase) && agora - ultimaDoPaciente >= JanelaDe24h
                    ? SituacaoDaConversa.JanelaFechada
                    : SituacaoDaConversa.AAtender
        };

    private static readonly TimeSpan JanelaDe24h = TimeSpan.FromHours(24);

    /// <summary>Os números das três abas.</summary>
    public static ContagemDaSituacao Contar(IEnumerable<AppConversationSummary> conversas, DateTimeOffset agora)
    {
        int aAtender = 0, resolvidas = 0, janela = 0;
        foreach (var c in conversas)
            switch (Situacao(c, agora))
            {
                case SituacaoDaConversa.Resolvidas: resolvidas++; break;
                case SituacaoDaConversa.JanelaFechada: janela++; break;
                default: aAtender++; break;
            }
        return new(aAtender, resolvidas, janela);
    }

    /// <summary>O selo da linha e do cabeçalho: "Resolvido" ou "Agendado" (sucesso), "Janela fechada" (neutro) ou nada.</summary>
    public static (string Texto, string Tom)? SeloDaSituacao(AppConversationSummary c, DateTimeOffset agora)
        => Selo(Situacao(c, agora), c.ResolvedReason);

    public static (string Texto, string Tom)? SeloDaSituacao(AppConversation c, DateTimeOffset agora)
        => Selo(Situacao(c, agora), c.ResolvedReason);

    private static (string, string)? Selo(SituacaoDaConversa s, string? motivo) => s switch
    {
        SituacaoDaConversa.Resolvidas => (motivo == AgendadoNoCrm ? "Agendado" : "Resolvido", "sucesso"),
        SituacaoDaConversa.JanelaFechada => ("Janela fechada", "neutro"),
        _ => null
    };

    /// <summary>O rótulo da aba.</summary>
    public static string Rotulo(SituacaoDaConversa s) => s switch
    {
        SituacaoDaConversa.Resolvidas => "Resolvidos",
        SituacaoDaConversa.JanelaFechada => "Janela fechada",
        _ => "A atender"
    };
}
