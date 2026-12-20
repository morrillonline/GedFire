namespace GedFire.Gen;

/// <summary>
/// The two print buttons of a family page and the styles they rely on. Print Page prints the page as it looks; Print
/// Document prints only the page's Register sketch, which is otherwise hidden. They are written into the page itself,
/// so they work with any template.
/// </summary>
internal static class PrintControls
{
    // The Register sketch's typeface, for Print Document and for a Register document shown on screen.
    const string RegisterLook = """font-family:Georgia,"Times New Roman",serif;font-size:11pt;line-height:1.45;color:#000""";

    const string RegisterRules = """
        .register h2.rg-title{font-size:14pt;font-weight:normal;margin:0 0 1em}
        .register p{margin:0 0 .5em}
        .register p+p{text-indent:1.5em}
        .register .rg-name{font-variant:small-caps;font-weight:bold}
        .register sup.gen{font-variant:normal}
        .register p.rg-lead{text-indent:0;margin-top:1em}
        .register ol.rg-children{list-style:none;margin:0 0 1em;padding:0}
        .register ol.rg-children li{margin:0 0 .35em;padding-left:3.8em;text-indent:-3.8em}
        .register .rg-ord{display:inline-block;width:3.2em;margin-right:.6em;text-align:right;text-indent:0;white-space:nowrap}
        .register ol.rg-children p{text-indent:0;margin:.25em 0 0}
        .register a,.register sup a.fn{color:#000;text-decoration:none}
        .register section.sources h3{font-size:11pt;font-weight:bold;margin:1.5em 0 .5em;border:0;padding:0;color:#000}
        .register ol.src{font-size:10pt}
        .register ol.src li::marker{color:#000;font-weight:normal}
        """;

    /// <summary>The Register sketch's styles with the sketch shown, for a document that is the sketch alone.</summary>
    public const string RegisterStyles = $$"""
        .register{display:block;{{RegisterLook}}}
        {{RegisterRules}}
        """;

    public const string Html = $$"""
        <style>
        .print-controls{display:flex;gap:8px;justify-content:flex-end;margin:0 0 12px}
        .print-controls button{font:inherit;font-size:13px;padding:4px 12px;cursor:pointer}
        .register{display:none}
        @media print{
        .print-controls{display:none}
        html.print-document body *:not(.register):not(.register *):not(:has(.register)){display:none!important}
        html.print-document body{background:#fff}
        html.print-document .register{display:block;{{RegisterLook}}}
        {{RegisterRules}}
        }
        </style>
        <div class="print-controls">
        <button type="button" onclick="print()">Print Page</button>
        <button type="button" onclick="var r=document.documentElement;r.classList.add('print-document');addEventListener('afterprint',function(){r.classList.remove('print-document')},{once:true});print()">Print Document</button>
        </div>

        """;

    /// <summary>Wraps a page's Register sketch, notes included, in the block only Print Document shows.</summary>
    public static string Document(string sketchHtml) =>
        "<section class=\"register\">\r\n" + sketchHtml + "</section>\r\n";
}
