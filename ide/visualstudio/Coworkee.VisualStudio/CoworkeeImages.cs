using System;
using Microsoft.VisualStudio.Imaging.Interop;

namespace Coworkee.VisualStudio
{
    /// <summary>Image monikers of Resources/Coworkee.imagemanifest.</summary>
    internal static class CoworkeeImages
    {
        public static readonly Guid Catalog = new Guid("3c5f9a1e-7b2d-4e8a-9c41-6d0f2b7e8a53");

        public static ImageMoniker Icon => new ImageMoniker { Guid = Catalog, Id = 1 };
    }
}
