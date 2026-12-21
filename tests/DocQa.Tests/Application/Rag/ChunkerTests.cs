using DocQa.Application.Rag;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocQa.Tests.Application.Rag
{
    public class ChunkerTests
    {
        [Fact]
        public void Splits_into_overlapping_chunks_that_cover_the_text()
        {
            var text = new string('a', 1000);

            var chunks = Chunker.Split(text, size: 400, overlap: 100).ToList();

            // Chunks start at 0, 300 and 600, and the last one reaches the end.
            Assert.Equal(3, chunks.Count);
            Assert.All(chunks, c => Assert.Equal(400, c.Length));
        }

        [Fact]
        public void Short_text_becomes_one_chunk()
        {
            var chunks = Chunker.Split("short text", size: 600, overlap: 100).ToList();

            Assert.Single(chunks);
            Assert.Equal("short text", chunks[0]);
        }
    }
}
