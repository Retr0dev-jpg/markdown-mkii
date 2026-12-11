namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
    public static EditResult InsertFootnote(string text, int start, int length)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        var used = new HashSet<int>();
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
                     text,
                     @"\[\^(\d+)\]",
                     System.Text.RegularExpressions.RegexOptions.None,
                     TimeSpan.FromMilliseconds(50)))
        {
            if (int.TryParse(match.Groups[1].Value, out var n))
            {
                used.Add(n);
            }
        }

        var index = 1;
        while (used.Contains(index))
        {
            index++;
        }

        // The marker goes after the selected words, which stay in the text.
        var marker = $"[^{index}]";
        var withMarker = text.Insert(start + length, marker);
        var definition = (withMarker.EndsWith('\n') ? string.Empty : "\n") + $"\n[^{index}]: ";
        var rebuilt = withMarker + definition;
        return new EditResult(rebuilt, rebuilt.Length, 0);
    }

    public static EditResult InsertFrontMatter(string text)
    {
        text ??= string.Empty;
        if (text.StartsWith("---", StringComparison.Ordinal))
        {
            return new EditResult(text, 0, 0);
        }

        var block = "---\ntitle: \n---\n\n";
        return new EditResult(block + text, 11, 0);
    }

    /// <summary>The kinds offered by Insert diagram, in menu order, with their fence language and sample.</summary>
    private static readonly (string Kind, string Language, string Sample)[] DiagramTemplates =
    [
        ("flowchart", "mermaid", "flowchart TD\nA[Start] --> B[End]"),
        ("sequence", "mermaid", "sequenceDiagram\nAlice->>Bob: Hello\nBob-->>Alice: Hi"),
        ("pie", "mermaid", "pie title Share\n\"A\": 40\n\"B\": 60"),
        ("state", "mermaid", "stateDiagram-v2\n[*] --> Idle\nIdle --> Active : start\nActive --> [*]"),
        ("class", "mermaid", "classDiagram\nAnimal <|-- Duck\nAnimal : +int age"),
        ("gantt", "mermaid", "gantt\ntitle Sprint\nsection Build\nDesign :a1, 2024-01-01, 3d\nCode :a2, after a1, 5d"),
        ("er", "mermaid", "erDiagram\nCUSTOMER ||--o{ ORDER : places\nORDER ||--|{ LINE : contains"),
        ("plantuml", "plantuml", "@startuml\nAlice -> Bob: hello\nBob --> Alice: hi\n@enduml"),
        ("usecase", "plantuml", "@startuml\nactor User\nUser --> (Login)\n(Login) --> (Home)\n@enduml"),
        ("object", "plantuml", "@startuml\nobject User\nobject Order\nUser --> Order\n@enduml"),
        ("deployment", "plantuml", "@startuml\nartifact App\nnode Server\n[App] --> [Server]\n@enduml"),
        ("mindmap", "mermaid", "mindmap\n  root((Idea))\n    Topic\n    Other"),
        ("gitgraph", "mermaid", "gitGraph\n    commit\n    commit id: \"A\"\n    commit id: \"B\""),
        ("timeline", "mermaid", "timeline\n    title History\n    2020 : Start\n    2024 : Now"),
        ("journey", "mermaid", "journey\n    title Day\n    section Home\n      Wake: 5: Me\n      Coffee: 3: Me"),
        ("quadrant", "mermaid", "quadrantChart\n    title Reach\n    Campaign A: [0.3, 0.6]\n    Campaign B: [0.45, 0.23]"),
        ("sankey", "mermaid", "sankey-beta\nA,B,10\nB,C,5"),
        ("xychart", "mermaid", "xychart-beta\n    title Sales\n    x-axis [jan, feb, mar]\n    bar [10, 20, 30]"),
        ("block", "mermaid", "block-beta\ncolumns 3\nA B C\nD space E"),
        ("timing", "plantuml", "@startuml\nrobust \"Web\" as WB\nconcise \"User\" as WU\n@0\nWU is Idle\nWB is Idle\n@enduml"),
        ("requirement", "mermaid", "requirementDiagram\n    requirement Auth {\n    id: 1\n    text: login\n    }\n    element App {\n    type: simulation\n    }\n    App - satisfies -> Auth"),
        ("nwdiag", "plantuml", "@startuml\nnwdiag {\n  network dmz {\n    web01;\n    web02;\n  }\n}\n@enduml"),
        ("c4", "mermaid", "C4Context\n    title Context\n    Person(user, \"User\", \"A user\")\n    System(app, \"App\", \"The app\")\n    Rel(user, app, \"Uses\")"),
        ("architecture", "mermaid", "architecture-beta\n    group api(cloud)[API]\n    service web(server)[Web]\n    service db(database)[Database]\n    web:R --> L:db"),
        ("packet", "mermaid", "packet-beta\ntitle DHCP\n0-15: \"Source Port\"\n16-31: \"Destination Port\""),
        ("kanban", "mermaid", "kanban\n  Todo\n    task1[Write docs]\n  Done\n    task2[Setup]"),
        ("radar", "mermaid", "radar-beta\n  title Skills\n  axis Communication, Leadership, Tech\n  curve team{0.8, 0.6, 0.9}"),
        ("salt", "plantuml", "@startsalt\n{\n  Login\n  [Username]\n  [Password]\n  [OK]\n}\n@endsalt"),
        ("treemap", "mermaid", "treemap-beta\n    title Files\n    \"Docs\"\n        \"README\": 40\n        \"Guide\": 20"),
        ("zenuml", "mermaid", "zenuml\n    title Order\n    Client->Shop.order() {\n      Shop->Stock.reserve()\n      return ok\n    }"),
        ("wbs", "plantuml", "@startwbs\n* Project\n** Task\n*** Sub\n@endwbs"),
        ("ganttpuml", "plantuml", "@startgantt\n[Design] lasts 3 days\n[Code] lasts 5 days\n@endgantt"),
        ("jsonpuml", "plantuml", "@startjson\n{\n  \"App\": {\n    \"Core\": \"1.0\"\n  }\n}\n@endjson"),
        ("yamlpuml", "plantuml", "@startyaml\nApp:\n  Core: 1.0\n@endyaml"),
        ("mindmappuml", "plantuml", "@startmindmap\n* Root\n** Child\n*** Leaf\n@endmindmap"),
        ("ditaa", "plantuml", "@startditaa\n+-----+\n| App |\n+-----+\n     |\n     v\n+----+\n| DB |\n+----+\n@endditaa"),
        ("regex", "plantuml", "@startregex\ntitle Flow\nalpha\nbeta\n@endregex"),
        ("ebnf", "plantuml", "@startebnf\ntitle syntax\nstart\nrule\n@endebnf"),
        ("archimate", "plantuml", "@startuml\narchimate #Technology \"App\"\narchimate #Application \"DB\"\n@enduml"),
        ("chen", "plantuml", "@startchen\nentity User {\n  id\n}\nentity Order {\n  id\n}\n@endchen"),
        ("ie", "plantuml", "@startie\nentity User {\n  id\n}\nentity Order {\n  id\n}\n@endie"),
        ("mathpuml", "plantuml", "@startmath\nalpha\nbeta\n@endmath"),
        ("latexpuml", "plantuml", "@startlatex\nE = mc^2\nF = ma\n@endlatex"),
        ("chronology", "plantuml", "@startchronology\n2020 : Start\n2021 : End\n@endchronology"),
        ("sdl", "plantuml", "@startsdl\n:Ready;\n:Working;\n@endsdl"),
        ("bpmn", "plantuml", "@startbpmn\nstart\n:Task;\nend\n@endbpmn"),
        ("boardpuml", "plantuml", "@startboard\n* Backlog\n** Task\n@endboard"),
        ("gitpuml", "plantuml", "@startgit\n*:Initial\n* Commit\n@endgit"),
        ("filespuml", "plantuml", "@startfiles\nfile App\nfile Core\n@endfiles"),
        ("jcckit", "plantuml", "@startjcckit\nChart\nPlot\n@endjcckit"),
        ("wireviz", "plantuml", "@startwireviz\nPower\nGround\n@endwireviz"),
        ("projectpuml", "plantuml", "@startproject\nDesign\nCode\n@endproject"),
        ("dotpuml", "plantuml", "@startdot\ndigraph G {\n  App -> Core\n}\n@enddot"),
        ("neato", "plantuml", "@startneato\ndigraph G {\n  App -> Core\n}\n@endneato"),
        ("circo", "plantuml", "@startcirco\ndigraph G {\n  App -> Core\n}\n@endcirco"),
        ("fdp", "plantuml", "@startfdp\ndigraph G {\n  App -> Core\n}\n@endfdp"),
        ("twopi", "plantuml", "@starttwopi\ndigraph G {\n  App -> Core\n}\n@endtwopi"),
        ("osage", "plantuml", "@startosage\ndigraph G {\n  App -> Core\n}\n@endosage"),
        ("patchwork", "plantuml", "@startpatchwork\ndigraph G {\n  App -> Core\n}\n@endpatchwork"),
        ("sfdp", "plantuml", "@startsfdp\ndigraph G {\n  App -> Core\n}\n@endsfdp"),
        ("nop", "plantuml", "@startnop\nApp\nCore\n@endnop"),
        ("rack", "plantuml", "@startrackdiag\nApp\nCore\n@endrackdiag"),
        ("packetpuml", "plantuml", "@startpacketdiag\nApp\nCore\n@endpacketdiag"),
        ("c4puml", "plantuml", "@startc4\nApp\nCore\n@endc4"),
        ("elk", "plantuml", "@startelk\nApp\nCore\n@endelk"),
        ("smetana", "plantuml", "@startsmetana\nApp\nCore\n@endsmetana"),
        ("vizjs", "plantuml", "@startvizjs\nApp\nCore\n@endvizjs"),
        ("svek", "plantuml", "@startsvek\nApp\nCore\n@endsvek"),
        ("teoz", "plantuml", "@startteoz\nApp\nCore\n@endteoz"),
        ("picpuml", "plantuml", "@startpic\nApp\nCore\n@endpic"),
        ("creole", "plantuml", "@startcreole\nApp\nCore\n@endcreole"),
        ("eps", "plantuml", "@starteps\nApp\nCore\n@endeps"),
        ("umlet", "plantuml", "@startumlet\nApp\nCore\n@endumlet"),
        ("jlatexmath", "plantuml", "@startjlatexmath\nApp\nCore\n@endjlatexmath"),
        ("cute", "plantuml", "@startcute\nApp\nCore\n@endcute"),
        ("flowpuml", "plantuml", "@startflow\nApp\nCore\n@endflow"),
        ("defpuml", "plantuml", "@startdef\nApp\nCore\n@enddef"),
        ("mappuml", "plantuml", "@startmap\nApp\nCore\n@endmap"),
        ("listpuml", "plantuml", "@startlist\nApp\nCore\n@endlist"),
        ("networkpuml", "plantuml", "@startnetwork\nApp\nCore\n@endnetwork"),
        ("xmipuml", "plantuml", "@startxmi\nApp\nCore\n@endxmi"),
        ("scxmlpuml", "plantuml", "@startscxml\nApp\nCore\n@endscxml"),
        ("junglepuml", "plantuml", "@startjungle\nApp\nCore\n@endjungle"),
        ("infopuml", "plantuml", "@startinfo\nApp\nCore\n@endinfo"),
        ("entitypuml", "plantuml", "@startentity\nApp\nCore\n@endentity"),
        ("sudokupuml", "plantuml", "@startsudoku\nApp\nCore\n@endsudoku"),
        ("packagepuml", "plantuml", "@startpackage\nApp\nCore\n@endpackage"),
        ("folderpuml", "plantuml", "@startfolder\nApp\nCore\n@endfolder"),
        ("framepuml", "plantuml", "@startframe\nApp\nCore\n@endframe"),
        ("cloudpuml", "plantuml", "@startcloud\nApp\nCore\n@endcloud"),
        ("nodepuml", "plantuml", "@startnode\nApp\nCore\n@endnode"),
        ("queuepuml", "plantuml", "@startqueue\nApp\nCore\n@endqueue"),
        ("databasepuml", "plantuml", "@startdatabase\nApp\nCore\n@enddatabase"),
        ("rectanglepuml", "plantuml", "@startrectangle\nApp\nCore\n@endrectangle"),
        ("storagepuml", "plantuml", "@startstorage\nApp\nCore\n@endstorage"),
        ("cardpuml", "plantuml", "@startcard\nApp\nCore\n@endcard"),
        ("stackpuml", "plantuml", "@startstack\nApp\nCore\n@endstack"),
        ("artifactpuml", "plantuml", "@startartifact\nApp\nCore\n@endartifact"),
        ("hexagonpuml", "plantuml", "@starthexagon\nApp\nCore\n@endhexagon"),
        ("boundarypuml", "plantuml", "@startboundary\nApp\nCore\n@endboundary"),
        ("controlpuml", "plantuml", "@startcontrol\nApp\nCore\n@endcontrol"),
        ("interfacepuml", "plantuml", "@startinterface\nApp\nCore\n@endinterface"),
        ("actorpuml", "plantuml", "@startactor\nApp\nCore\n@endactor"),
        ("agentpuml", "plantuml", "@startagent\nApp\nCore\n@endagent"),
        ("labelpuml", "plantuml", "@startlabel\nApp\nCore\n@endlabel"),
        ("personpuml", "plantuml", "@startperson\nApp\nCore\n@endperson"),
        ("circlepuml", "plantuml", "@startcircle\nApp\nCore\n@endcircle"),
        ("collectionspuml", "plantuml", "@startcollections\nApp\nCore\n@endcollections"),
        ("togetherpuml", "plantuml", "@starttogether\nApp\nCore\n@endtogether"),
        ("notepuml", "plantuml", "@startnote\nApp\nCore\n@endnote"),
        ("boxpuml", "plantuml", "@startbox\nApp\nCore\n@endbox"),
        ("ovalpuml", "plantuml", "@startoval\nApp\nCore\n@endoval"),
        ("roundedpuml", "plantuml", "@startrounded\nApp\nCore\n@endrounded"),
        ("hiddenpuml", "plantuml", "@starthidden\nApp\nCore\n@endhidden"),
        ("partitionpuml", "plantuml", "@startpartition\nApp\nCore\n@endpartition"),
        ("grouppuml", "plantuml", "@startgroup\nApp\nCore\n@endgroup"),
        ("objectpuml", "plantuml", "@startobject\nApp\nCore\n@endobject"),
        ("treepuml", "plantuml", "@starttree\nApp\nCore\n@endtree"),
        ("legendpuml", "plantuml", "@startlegend\nApp\nCore\n@endlegend"),
        ("lanepuml", "plantuml", "@startlane\nApp\nCore\n@endlane"),
        ("swimpuml", "plantuml", "@startswim\nApp\nCore\n@endswim"),
        ("headerpuml", "plantuml", "@startheader\nApp\nCore\n@endheader"),
        ("footerpuml", "plantuml", "@startfooter\nApp\nCore\n@endfooter"),
        ("titlepuml", "plantuml", "@starttitle\nApp\nCore\n@endtitle"),
        ("captionpuml", "plantuml", "@startcaption\nApp\nCore\n@endcaption"),
        ("newpagepuml", "plantuml", "@startnewpage\nApp\nCore\n@endnewpage"),
    ];

    public static IReadOnlyList<string> DiagramKinds { get; } = [.. DiagramTemplates.Select(template => template.Kind)];

    public static EditResult InsertMermaid(string text, int start, int length, string? kind = "flowchart")
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        var selected = text.Substring(start, length).Trim('\r', '\n');
        var key = (kind ?? "flowchart").Trim();
        var template = Array.Find(DiagramTemplates, item => item.Kind.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (template.Kind is null)
        {
            template = DiagramTemplates[0];
        }

        var body = selected.Length == 0 ? template.Sample.Replace("\n", PreferredNewline(text), StringComparison.Ordinal) : selected;
        var marker = FenceMarker(body);
        return InsertFencedBlock(text, start, length, marker + template.Language, marker, body);
    }
}
