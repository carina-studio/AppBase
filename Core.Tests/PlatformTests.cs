using NUnit.Framework;
using System;
using System.IO;

namespace CarinaStudio
{
    /// <summary>
    /// Tests of <see cref="Platform"/>.
    /// </summary>
    [TestFixture]
    class PlatformTests
    {
        /// <summary>
        /// Test for grouping paths by directory.
        /// </summary>
        [Test]
        public void GroupingPathsByDirectoryTest()
        {
            // prepare paths
            var directory1 = Path.Combine(Path.GetTempPath(), "Directory1");
            var directory2 = Path.Combine(Path.GetTempPath(), "Directory2");
            var file1 = Path.Combine(directory1, "File1.txt");
            var file2 = Path.Combine(directory2, "File2.txt");
            var file3 = Path.Combine(directory1, "File3.txt");
            var subDirectory = Path.Combine(directory1, "SubDirectory");

            // group paths
            var groups = Platform.GroupPathsByDirectory([ file1, file2, file3, subDirectory + Path.DirectorySeparatorChar, "" ]);
            Assert.That(groups.Count, Is.EqualTo(2));
            Assert.That(groups[0].DirectoryPath, Is.EqualTo(directory1));
            Assert.That(groups[0].Paths, Is.EqualTo(new[] { file1, file3, subDirectory }));
            Assert.That(groups[1].DirectoryPath, Is.EqualTo(directory2));
            Assert.That(groups[1].Paths, Is.EqualTo(new[] { file2 }));

            // group nothing
            Assert.That(Platform.GroupPathsByDirectory([]).Count, Is.EqualTo(0));
        }


        /// <summary>
        /// Test for opening file manager with multiple paths.
        /// </summary>
        [Test]
        public void OpeningFileManagerWithMultiplePathsTest()
        {
            // null paths
            Assert.Throws<ArgumentNullException>(() => Platform.OpenFileManager((string[])null!));

            // no path
            Assert.DoesNotThrow(() => Platform.OpenFileManager(Array.Empty<string>()));
        }
    }
}
