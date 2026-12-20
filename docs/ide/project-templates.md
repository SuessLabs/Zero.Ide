---
title: New Project templates
---

# New Project templates

Choose **File > New Project…** or **New Project…** on the Welcome Page. Select a template, click **Next**, and choose names and a parent location. The solution name follows the project name until you change it. The preview shows the output tree. **Previous** keeps your edits. The second **Next** creates and opens the solution with the new project selected for F5.

The wizard creates a new solution folder. It refuses to replace an existing folder. The project can live directly inside it or in its own subfolder. Optional Git initialization uses the installed Git command and can include a starter `.gitignore`.

## Contribute a template

The [ZeroCompiler manifest](../../source/Addins/Zero.Ide.Addins.ZeroCompiler/ZeroCompiler.addin.xml), [Console project](../../source/Addins/Zero.Ide.Addins.ZeroCompiler/Templates/ZeroCompiler/Console.xpt.xml) and [Console source](../../source/Addins/Zero.Ide.Addins.ZeroCompiler/Templates/ZeroCompiler/Console.xft.xml) are working examples. The console example targets Windows and uses the CLI's bundled `windows/console.zh`.

The following three files form a standalone Lite.Addins package. Put them together in a subdirectory of the IDE's user add-in directory, for example `%LOCALAPPDATA%\ZeroIDE\Addins\Packages\Example.Templates` on Windows. Restart the IDE and select **Examples**. Use unique IDs for your own contributions.

### Example.addin.xml

```xml
<Addin id="Example.Templates" version="1.0">
  <Dependencies>
    <Addin id="Zero.Ide" version="1.0" />
  </Dependencies>
  <Extension path="/Zero/Ide/ProjectTemplates">
    <ProjectTemplate id="Example.App" file="App.xpt.xml" />
  </Extension>
  <Extension path="/Zero/Ide/FileTemplates">
    <FileTemplate id="Example.Main" file="Main.xft.xml" />
  </Extension>
</Addin>
```

### App.xpt.xml

```xml
<Template>
  <TemplateConfiguration>
    <_Name>Example Project</_Name>
    <_Description>Creates a minimal assembly project with a readme.</_Description>
    <Category>Examples</Category>
    <LanguageName>ZASM</LanguageName>
  </TemplateConfiguration>
  <Solution name="${SolutionName}" directory=".">
    <Project name="${ProjectName}" directory="." type="zproj">
      <Options>
        <Entry Path="src/main.zasm" />
      </Options>
      <Files>
        <FileTemplateReference TemplateID="Example.Main" name="src/main.zasm" />
        <File name="README.md"># ${ProjectName}</File>
      </Files>
    </Project>
  </Solution>
</Template>
```

### Main.xft.xml

```xml
<Template>
  <TemplateFiles>
    <File name="main.zasm"><![CDATA[; ${ProjectName}
start:
  ret
]]></File>
  </TemplateFiles>
</Template>
```

## Supported format

Zero follows the XML contribution model in MonoDevelop's [project template guide](https://www.monodevelop.com/developers/articles/creating-a-simple-project-template/) and [project model guide](https://www.monodevelop.com/developers/articles/how-to-extend-the-project-model/). The host uses Lite.Addins and Zero workspace formats.

* Define one `Project` inside `Solution` or `Combine`. The wizard controls both names, directories and the startup project.
* Use `type="zproj"` with `Entry` or `type="nsisproj"` with `Startup`. Children of project `Options` become manifest elements. Without an explicit entry, the first generated file is the startup file. Additional files appear in Solution Explorer.
* Use `File` with inline text, CDATA or `src="path/to/text"` relative to the defining XML file. A `FileTemplateReference` can override a single file's default name. Use forward slashes in relative paths. Parent traversal is rejected.
* `${ProjectName}` and `${SolutionName}` expand in output filenames, file contents and project option attributes.
* Package the XML and source files alongside the manifest. For SDK projects, copy them to both build and publish output as in [ZeroCompiler.csproj](../../source/Addins/Zero.Ide.Addins.ZeroCompiler/Zero.Ide.Addins.ZeroCompiler.csproj).
* MonoDevelop assemblies, custom project bindings, multi-project definitions, package installation and scripted post-creation actions are outside this implementation. File templates are reused by project templates. **File > New** still opens a blank document.
