using MarkdownMkII.Services.Localization;

namespace MarkdownMkII.ViewModels;
public static class CommandPresentation
{
    public static string Category(string id) => Strings.T("CommandCategory" + CategoryId(id));
    private static string CategoryId(string id)
    {
        if (id.StartsWith("ensure", StringComparison.OrdinalIgnoreCase) || id.Contains("Yaml", StringComparison.OrdinalIgnoreCase) || id == "frontMatter")
            return "Metadata";
        if (id.StartsWith("new", StringComparison.Ordinal) || id is "protectNote" or "unprotectNote" or "lockNotes" or "unlockNotes" or "open" or "quickOpen" or "searchNotes" or "close" or "save" or "rename" or "duplicateNote" or "star" or "history" or "extractNote")
            return "Notes";
        if (id.StartsWith("export", StringComparison.Ordinal) || id is "print" or "share" or "copyMd" or "copyHtml")
            return "Export";
        if (id.StartsWith("view", StringComparison.Ordinal) || id.StartsWith("zoom", StringComparison.Ordinal) || id is "palette" or "replace" or "refreshPreview" or "inspector" or "find" or "goToLine" or "goToHeading" or "goToDefinition" or "focus" or "immersive" or "slides" or "nextSlide" or "prevSlide" or "kanban" or "diff" or "wrap" or "nextIssue" or "prevIssue" || id.Contains("fold", StringComparison.OrdinalIgnoreCase))
            return "View";
        if (id.StartsWith("insert", StringComparison.Ordinal) || id is "link" or "image" or "wiki" or "footnote" or "table" or "fence" or "rule" or "math" or "mathBlock" or "mermaid" or "callout" or "toc" or "timestamp" or "definition" or "blockId" or "bibliography")
            return "Insert";
        return "Format";
    }

    public static string Keywords(string id) => id switch
    {
        "bold" => "bold grassetto forte",
        "italic" => "corsivo italic inclinato",
        "strike" => "barrato cancellato strikethrough",
        "new" => "crea scrivi nuova nota",
        "open" => "importa file markdown",
        "quickOpen" => "cerca apri nota libreria",
        "searchNotes" => "cerca filtra note barra laterale search",
        "star" => "preferito stella importante favorite",
        "wiki" => "collega nota wikilink",
        "find" => "cerca trova testo search",
        "exportMd" => "esporta salva copia markdown file",
        "close" => "chiudi editor torna libreria",
        _ => ""
    };
}
