# Curated presentation recovered from c395ec6c. No Git dependency at runtime.
# The generated HTML supplies live evidence; this template owns historical UI.
function Update-CuratedDocumentationReferences([string]$Html, [string]$ReferenceMap) {
    $moves = Get-Content -LiteralPath $ReferenceMap -Raw -Encoding UTF8 | ConvertFrom-Json
    $functional = [regex]::Match($Html, '(?m)^var FUNCTIONAL_V1 = (.*);\r?$')
    if (!$functional.Success) { throw 'Missing functional snapshot in HTML' }
    $functionalText = $functional.Value
    $Html = $Html.Replace($functional.Value, '{{DOCUMENTATION_REFERENCE_SNAPSHOT}}')
    foreach ($entry in $moves.PSObject.Properties) {
        $from = $entry.Name
        $to = [string]$entry.Value
        if ($from -notmatch '^docs/[\w./-]+\.md$' -or $to -notmatch '^docs/[\w./-]+\.md$' -or
            $from -match '(^|/)\.\.?(/|$)' -or $to -match '(^|/)\.\.?(/|$)') {
            throw 'Expected explicit local Markdown relocation paths'
        }
        # Root paths occur in datasets; hrefs resolve from progress-dashboard/index.html.
        $Html = $Html.Replace($from, $to)
        # Evidence quotations are immutable, even if they contain a former path.
        $functionalText = $functionalText.Replace('"path":"' + $from + '"', '"path":"' + $to + '"')
        $functionalText = $functionalText.Replace('"' + $from + '":', '"' + $to + '":')
        foreach ($quote in @("'", '"')) {
            $Html = $Html.Replace('href=' + $quote + '../' + $from.Substring(5) + $quote,
                'href=' + $quote + '../' + $to.Substring(5) + $quote)
            $Html = $Html.Replace('href=' + $quote + '../' + $from.Substring(5) + '#',
                'href=' + $quote + '../' + $to.Substring(5) + '#')
        }
    }
    return $Html.Replace('{{DOCUMENTATION_REFERENCE_SNAPSHOT}}', $functionalText)
}

function Merge-CuratedDashboard([string]$GeneratedHtml, [string]$ProjectRoot) {
    $templateRoot = Join-Path $ProjectRoot 'docs/progress-dashboard/templates'
    $template = Get-Content (Join-Path $templateRoot 'dashboard-curated.html') -Raw -Encoding UTF8
    $manifest = Get-Content (Join-Path $templateRoot 'dashboard-curated.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($id in $manifest.dynamicSections) {
        $pattern = "(?s)<section id='" + [regex]::Escape($id) + "'.*?</section>"
        $matches = [regex]::Matches($GeneratedHtml, $pattern)
        if ($matches.Count -ne 1) { throw "Expected one generated section: $id" }
        $template = $template.Replace('{{SECTION:' + $id + '}}', $matches[0].Value)
    }
    foreach ($property in $manifest.historicalPanels.PSObject.Properties) {
        $name = $property.Name
        $match = [regex]::Match($GeneratedHtml, '(?m)^var ' + $name + ' = (.*);\r?$')
        if (!$match.Success) { throw "Missing generated dataset: $name" }
        $current = $match.Groups[1].Value | ConvertFrom-Json
        if ($name -eq 'SEARCH_INDEX') {
            $keys = @{}
            $merged = @($current)
            foreach ($item in $current) { $keys[$item.kind + '|' + $item.target + '|' + $item.label] = $true }
            foreach ($item in $property.Value) {
                if (!$keys.ContainsKey($item.kind + '|' + $item.target + '|' + $item.label)) {
                    $item.label = '[Historico] ' + $item.label
                    $merged += $item
                }
            }
            $json = ConvertTo-Json -InputObject @($merged) -Depth 30 -Compress
        } else {
            $merged = [ordered]@{}
            foreach ($entry in $property.Value.PSObject.Properties) {
                $merged[$entry.Name] = "<p class='muted-note'>Referencia historica de c395ec6c; no detectada en el analisis actual.</p>" + $entry.Value
            }
            foreach ($entry in $current.PSObject.Properties) { $merged[$entry.Name] = $entry.Value }
            $json = ConvertTo-Json -InputObject $merged -Depth 30 -Compress
        }
        $template = $template.Replace('{{DATA:' + $name + '}}', $json)
    }
    $functional = Get-Content (Join-Path $ProjectRoot 'docs/progress-dashboard/data/functional-v1.json') -Raw -Encoding UTF8 | ConvertFrom-Json | ConvertTo-Json -Depth 30 -Compress
    # Escape HTML script terminators in evidence; retain JSON semantics.
    $functional = $functional.Replace('<', '\u003c').Replace('>', '\u003e').Replace('&', '\u0026')
    $template = $template.Replace('{{DATA:FUNCTIONAL_V1}}', $functional)
    # DH-005: real generation metadata from the generated footer (dashboard-model-v12.json), never a date frozen in the template.
    $generated = [regex]::Match($GeneratedHtml, "<footer class='footer'>\s*<p>Generated: ([^<]+?) &middot;")
    if (!$generated.Success) { throw 'Missing generated footer metadata' }
    $template = $template.Replace('{{META:GENERATED}}', $generated.Groups[1].Value)
    if ($template -match '\{\{(?:SECTION|DATA|META):') { throw 'Unresolved curated dashboard slot' }
    foreach ($id in @($manifest.curatedSections) + @($manifest.dynamicSections)) {
        if ([regex]::Matches($template, "<section id='" + [regex]::Escape($id) + "'").Count -ne 1) {
            throw "Missing or duplicated dashboard section: $id"
        }
    }
    # Every curated section must survive byte-for-byte (apart from line endings).
    $sourceTemplate = Get-Content (Join-Path $templateRoot 'dashboard-curated.html') -Raw -Encoding UTF8
    foreach ($id in $manifest.curatedSections) {
        $pattern = "(?s)<section id='" + [regex]::Escape($id) + "'.*?</section>"
        if ([regex]::Match($sourceTemplate, $pattern).Value -cne [regex]::Match($template, $pattern).Value) {
            throw "Curated section changed during composition: $id"
        }
    }
    return $template
}
