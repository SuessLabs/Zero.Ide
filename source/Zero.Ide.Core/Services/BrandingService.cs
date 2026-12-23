// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Xml.Linq;

namespace Zero.Ide.Core.Services;

/// <summary>Provides functionality for managing application branding.</summary>
public static class BrandingService
{
  public const string DefaultApplicationName = "ZeroIDE";
  public const string DefaultEnvironmentVariable = "ZERO_IDE";

  public static readonly string? ProfileDirectoryName;

  private static string _applicationLongName = DefaultApplicationName;
  private static string _applicationName = DefaultApplicationName;
  ////private static XDocument? _brandingDocument;
  ////private static XDocument? _localizedBrandingDocument;

  static BrandingService()
  {
    ApplicationName = DefaultApplicationName;
    ProfileDirectoryName = GetString("ProfileDirectoryName");
  }

  public static event EventHandler? ApplicationNameChanged;

  public static string ApplicationLongName
  {
    get => _applicationLongName;

    set
    {
      if (string.IsNullOrEmpty(value))
        value = DefaultApplicationName;

      if (_applicationLongName != value)
      {
        _applicationLongName = value;
        OnApplicationNameChanged();
      }
    }
  }

  public static string ApplicationName
  {
    get => _applicationName;

    set
    {
      if (string.IsNullOrEmpty(value))
        value = DefaultApplicationName;

      if (_applicationName != value)
      {
        _applicationName = value;
        OnApplicationNameChanged();
      }
    }
  }

  public static string BrandApplicationLongName(string s)
  {
    return s.Replace(DefaultApplicationName, ApplicationLongName);
  }

  public static string BrandApplicationName(string s)
  {
    return s.Replace(DefaultApplicationName, ApplicationName);
  }

  public static string BrandEnvironmentVariable(string envVar)
  {
    return envVar.Replace(DefaultEnvironmentVariable, ProfileDirectoryName?.ToUpper());
  }

  public static XElement? GetElement(params string[] keyPath)
  {
    ArgumentNullException.ThrowIfNull(keyPath);

    if (keyPath.Length == 0)
      throw new ArgumentException();

    // Currently not in use
    /*
    if (_localizedBrandingDocument != null)
    {
      var el = GetElement(_localizedBrandingDocument, keyPath);
      if (el != null)
        return el;
    }

    if (_brandingDocument != null)
    {
      var el = GetElement(_brandingDocument, keyPath);
      if (el != null)
        return el;
    }
    */

    return null;
  }

  /// <summary>Gets the string value of the element at the specified key path or NULL.</summary>
  /// <param name="keyPath">The ordered set of keys that identifies the path to the target element.</param>
  /// <returns>The string value of the matching element, or <see langword="null"/> if no element is found.</returns>
  public static string? GetString(params string[] keyPath)
  {
    var xmlElement = GetElement(keyPath);
    return xmlElement is null ? null : (string)xmlElement;
  }

  private static XElement? GetElement(XDocument doc, string[] keyPath)
  {
    int idx = 0;

    if (doc is null || doc.Root is null)
      return null;

    XElement? element = doc.Root;

    do
    {
      element = element.Element(keyPath[idx++]);
    } while (idx < keyPath.Length && element is not null);

    return element;
  }

  // Notify subscribers that the application name has changed.
  private static void OnApplicationNameChanged()
  {
    // TODO: Consider using Lite.EventIPC
    ApplicationNameChanged?.Invoke(null, new EventArgs());
  }
}
