// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;

namespace Zero.Ide.Extensibility.Welcome;

/// <summary>A headline and its destination in the browser.</summary>
/// <param name="Title">Headline displayed on the Welcome Page.</param>
/// <param name="Link">Destination opened when the reader selects the article.</param>
public sealed record IdeNewsArticle(string Title, Uri Link);
