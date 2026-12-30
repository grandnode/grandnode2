using System.Text.RegularExpressions;
using Grand.Modules.Tests.Installer;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Modules.Tests.Views;

/// <summary>
///     Vue compiles the markup of every <c>vue-island</c>, so a name Razor prints there needs <c>v-pre</c> on the
///     element that holds it to be shown as text. Rendering the views needs the whole application, so the markup is
///     read instead: which views end up inside an island follows from the partials, view components and layout
///     sections they are included by.
///     Not covered: text written by tag helpers (asp-items, asp-for, asp-validation-summary), text written from an
///     @functions block, values inside Vue expressions and view components invoked by a name known only at run time.
/// </summary>
[TestClass]
public class StorefrontTextViewTests
{
    private static readonly string Src = Path.Combine(RepositoryPaths.Root, "src");
    private static readonly string[] SkippedFolders = ["bin", "obj", "node_modules", "wwwroot", "Areas"];

    //rendered to a string and compiled whole by displayPopup in the storefront's app.js
    private static readonly string[] PopupViews = ["Common/PrivacyPreference", "Newsletter/NewsletterCategory"];

    //resources, urls and form helpers, and values the store computes: numbers, dates, prices and result messages
    private static readonly Regex NotAName = new(
        """
        ^@(Loc\["[^"]*"\]$|Html\.(Raw\(Loc\["[^"]*"\]\)|AntiForgeryToken\(|Hidden\(|Password\(|ActionLink\(Loc)|Json\.Serialize\(|Url\.|await\s|NordicText\.)
        |\{\{
        |\.ToString\((CultureInfo|"g"|"0\.0"|"tt|"MMMM")
        |(Price|PriceWithDiscount|LowestPrice30Days|HighestBid|StartPrice|PickupFee|ChargeStr|CurrencyCode)\)?$
        |(Quantity|PostCount|TotalReviews|StepNumber|pageNumber|\.Year|@\(i|@\(discount)\)?$
        |(HeaderQuantity|Categories\.TotalProducts|Products\.Tags\.Count)"|Model\.OrderNumber\)$
        |^@\(?(addTo(Cart|Wishlist)Text|badge|controlId)\)?$|^@Model\.Result$
        |^@Html\.Raw\(Model\)$
        """, RegexOptions.IgnorePatternWhitespace);

    [TestMethod]
    public void Names_InsideVueIslands_AreShownAsText()
    {
        var views = ReadViews();
        var compiled = CompiledViews(views);

        var problems = views
            .SelectMany(view => view.Value.Texts
                .Where(text => IsCompiled(text.Scope, compiled.Contains(view.Key)) && !NotAName.IsMatch(text.Code))
                .Select(text => $"{view.Key}({text.Line}): {text.Code} needs v-pre"))
            .ToList();

        Assert.AreEqual(0, problems.Count, Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [TestMethod]
    public void Scan_FollowsPartialsComponentsAndSections()
    {
        var compiled = CompiledViews(ReadViews());

        foreach (var view in new[]
                 {
                     "Web/Grand.Web/Views/Shared/Partials/CatalogProductView.cshtml", //partial
                     "Web/Grand.Web/Views/Shared/Components/VendorNavigation/Default.cshtml", //view component
                     "Web/Grand.Web/Views/Blog/Components/BlogTags/Default.cshtml", //layout section
                     "Plugins/Theme.Nordic/Views/Nordic/Shared/Partials/CatalogProductView.cshtml" //theme
                 })
            Assert.IsTrue(compiled.Contains(view), $"{view} is not recognized as part of an island");
        Assert.IsFalse(compiled.Contains("Web/Grand.Web/Views/Product/Partials/Breadcrumbs.cshtml"));
    }

    [TestMethod]
    [DataRow("<h1>@Model.Name</h1>", false)]
    [DataRow("<div vue-island><h1>@Model.Name</h1></div>", true)]
    [DataRow("<div vue-island><h1 v-pre>@Model.Name</h1></div>", false)]
    [DataRow("<div vue-island><h1 v-pre>@Loc[\"x\"]</h1><b>@(Model.Name)</b></div>", true)]
    [DataRow("<div vue-island><a href=\"@Url.RouteUrl(\"x\", new { Model.Name })\" title=\"@Model.Name\">x</a></div>", false)]
    [DataRow("<div vue-island><input @if (a) { <text> checked</text> } value=\"@Model.Name\"></div>", false)]
    [DataRow("<div v-pre><div vue-island>@Model.Name</div></div>", true)]
    [DataRow("<div vue-island></div><p>@Model.Name</p>", false)]
    public void Scan_FindsNamesPrintedForVue(string markup, bool found)
    {
        Assert.AreEqual(found, new View(markup).Texts.Any(text => IsCompiled(text.Scope, false)));
    }

    private static bool IsCompiled(Scope scope, bool viewIsCompiled)
    {
        return !scope.Raw && (scope.Island || viewIsCompiled);
    }

    //path below src -> view
    private static Dictionary<string, View> ReadViews()
    {
        return new[] { "Web/Grand.Web/Views", "Plugins", "Modules" }
            .SelectMany(dir => ViewFiles(Path.Combine(Src, dir)))
            .ToDictionary(file => Path.GetRelativePath(Src, file).Replace('\\', '/'), file => new View(File.ReadAllText(file)));
    }

    private static IEnumerable<string> ViewFiles(string dir)
    {
        return Directory.GetFiles(dir, "*.cshtml").Concat(Directory.GetDirectories(dir)
            .Where(sub => !SkippedFolders.Contains(Path.GetFileName(sub))).SelectMany(ViewFiles));
    }

    //the views that are, at least in one place, included from inside an island
    private static HashSet<string> CompiledViews(Dictionary<string, View> views)
    {
        var sections = views.Values.SelectMany(view => view.Includes)
            .Where(include => include.Section != "" && IsCompiled(include.Scope, false))
            .Select(include => include.Section).ToHashSet();
        foreach (var view in views.Values) view.CompileSections(sections);

        var compiled = new HashSet<string>();
        var queue = new Queue<string>(views.Keys.Where(key => PopupViews.Any(popup => key.EndsWith($"/{popup}.cshtml"))));
        foreach (var view in views.Values) Follow(view, false);
        while (queue.TryDequeue(out var next))
            if (compiled.Add(next))
                Follow(views[next], true);
        return compiled;

        void Follow(View view, bool viewIsCompiled)
        {
            foreach (var include in view.Includes.Where(x => x.Section == "" && IsCompiled(x.Scope, viewIsCompiled)))
            foreach (var key in views.Keys.Where(include.Matches))
                queue.Enqueue(key);
        }
    }

    /// <summary>
    ///     Where a piece of a view stands: inside an island, and whether Vue leaves it alone (v-pre, script, style)
    /// </summary>
    private record struct Scope(bool Island, bool Raw);

    private record Text(int Position, int Line, string Code, Scope Scope);

    private record Include(int Position, string Partial, string Component, string Section, Scope Scope)
    {
        public bool Matches(string view)
        {
            if (Partial != "") return view.EndsWith($"/{Partial}.cshtml");
            //a widget zone may show the component of any plugin
            return Component == "widget"
                ? view.StartsWith("Plugins/") && view.Contains("/Components/") && !view.StartsWith("Plugins/Theme.")
                : view.Contains($"/Components/{Component}/", StringComparison.OrdinalIgnoreCase);
        }
    }

    private class View
    {
        private static readonly Regex Comment = new(@"@\*.*?\*@|<!--.*?-->|@functions\s*\{.*?\n\}", RegexOptions.Singleline);
        private static readonly Regex SectionStart = new(@"@section\s+(\w+)\s*\{");
        private static readonly Regex OpenTag = new(@"\G<([A-Za-z][\w:-]*)(?=[\s/>])");
        private static readonly Regex CloseTag = new(@"\G</([\w:-]+)\s*>");
        private static readonly Regex Block = new(@"\G@(if|for|foreach|switch)\s*(?=\()|\G@(?=\{)|\G\s*else(\s+if\s*(?=\())?\s*(?=[({])");
        private static readonly Regex Expression = new(@"\G@(?!(if|for|foreach|while|switch|using|model|inject|section|functions|lock|try|do)\b)(await\s+)?(?=[A-Za-z_(])\w*");
        private static readonly Regex Member = new(@"\G[?!]?\.\w+(<[\w, ]+>(?=\())?");
        private static readonly Regex IncludeCode = new(
            """\G(@await\s+|@)?(<partial\s+name="(?<partial>[^"]+)"|Html\.(Render)?Partial(Async)?\("(?<partial>[^"]+)"|Component\.InvokeAsync\("(?<component>[^"]+)"|<vc:(?<component>[\w-]+)|RenderSectionAsync\("(?<section>\w+)")""");
        private static readonly string[] VoidTags = ["area", "br", "col", "hr", "img", "input", "link", "meta", "source", "wbr"];

        private readonly string _markup;

        public View(string markup)
        {
            //blanked rather than removed, so positions still give the line
            _markup = Comment.Replace(markup, m => Regex.Replace(m.Value, "[^\n]", " "));
            Read();
        }

        public List<Text> Texts { get; } = [];
        public List<Include> Includes { get; } = [];

        //what a layout renders inside an island is compiled, whichever view defines it
        public void CompileSections(HashSet<string> names)
        {
            foreach (Match m in SectionStart.Matches(_markup))
            {
                if (!names.Contains(m.Groups[1].Value)) continue;
                var end = SkipBrackets(m.Index + m.Length - 1);
                for (var i = 0; i < Texts.Count; i++)
                    if (Texts[i].Position > m.Index && Texts[i].Position < end)
                        Texts[i] = Texts[i] with { Scope = Texts[i].Scope with { Island = true } };
                for (var i = 0; i < Includes.Count; i++)
                    if (Includes[i].Position > m.Index && Includes[i].Position < end)
                        Includes[i] = Includes[i] with { Scope = Includes[i].Scope with { Island = true } };
            }
        }

        private void Read()
        {
            var open = new List<(string Tag, Scope Scope)>();
            for (var i = 0; i < _markup.Length;)
            {
                var scope = open.Count > 0 ? open[^1].Scope : default;
                var include = IncludeCode.Match(_markup, i);
                if (include.Success)
                    Includes.Add(new Include(i, include.Groups["partial"].Value.Replace(".cshtml", ""),
                        include.Groups["component"].Value.Replace("-", "").ToLowerInvariant(),
                        include.Groups["section"].Value, scope));

                if (OpenTag.Match(_markup, i) is { Success: true } tag)
                {
                    var end = SkipTag(i + tag.Length);
                    var name = tag.Groups[1].Value;
                    if (!VoidTags.Contains(name) && _markup[end - 2] != '/')
                        open.Add((name, ScopeOf(name, _markup[i..end], scope)));
                    i = end;
                }
                else if (CloseTag.Match(_markup, i) is { Success: true } close)
                {
                    var start = open.FindLastIndex(x => x.Tag == close.Groups[1].Value);
                    if (start >= 0) open.RemoveRange(start, open.Count - start);
                    i += close.Length;
                }
                else if (_markup[i] == '@' && SkipExpression(i) is var next && next > i)
                {
                    if (!include.Success)
                        Texts.Add(new Text(i, _markup.AsSpan(0, i).Count('\n') + 1, _markup[i..next], scope));
                    i = next;
                }
                else
                {
                    i += include.Success ? include.Length : _markup.AsSpan(i).StartsWith("@@") ? 2 : 1;
                }
            }
        }

        private static Scope ScopeOf(string name, string tag, Scope parent)
        {
            var pre = Regex.IsMatch(tag, @"\sv-pre\b") || name is "script" or "style";
            //an island nested in another is lifted out and compiled on its own; a <template id> is a component's template
            var root = Regex.IsMatch(tag, @"\svue-island\b") || (name == "template" && Regex.IsMatch(tag, @"\sid=") && !tag.Contains(" v-"));
            return root ? new Scope(true, pre) : new Scope(parent.Island, parent.Raw || pre);
        }

        //past the end of the tag; Razor blocks and expressions among the attributes may hold quotes and brackets
        private int SkipTag(int i)
        {
            var quote = '\0';
            while (i < _markup.Length)
            {
                var block = quote == '\0' ? Block.Match(_markup, i) : Match.Empty;
                if (block.Success)
                {
                    i += block.Length;
                    if (_markup[i] == '(') i = SkipBrackets(i);
                    while (char.IsWhiteSpace(_markup[i])) i++;
                    i = SkipBrackets(i);
                    continue;
                }

                var next = _markup[i] == '@' ? SkipExpression(i) : i;
                if (next > i)
                {
                    i = next;
                    continue;
                }

                var c = _markup[i++];
                if (quote != '\0') quote = c == quote ? '\0' : quote;
                else if (c is '"' or '\'') quote = c;
                else if (c == '>') break;
            }

            return i;
        }

        //past the end of the @expression at i, or i when there is none
        private int SkipExpression(int i)
        {
            var start = Expression.Match(_markup, i);
            if (!start.Success || (i > 0 && (char.IsLetterOrDigit(_markup[i - 1]) || _markup[i - 1] == '@'))) return i;

            var end = i + start.Length;
            if (start.Length == 1) return SkipBrackets(end);
            while (end < _markup.Length)
                if (_markup[end] is '(' or '[') end = SkipBrackets(end);
                else if (Member.Match(_markup, end) is { Success: true } member) end += member.Length;
                else break;
            return end;
        }

        //past the bracket that closes the one at i
        private int SkipBrackets(int i)
        {
            var depth = 0;
            for (; i < _markup.Length; i++)
                switch (_markup[i])
                {
                    case '(' or '[' or '{':
                        depth++;
                        break;
                    case ')' or ']' or '}':
                        if (--depth == 0) return i + 1;
                        break;
                    case '"':
                        while (++i < _markup.Length && _markup[i] != '"')
                            if (_markup[i] == '\\') i++;
                        break;
                }

            return _markup.Length;
        }
    }
}
