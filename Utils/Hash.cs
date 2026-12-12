using System;
using System.Buffers;
using System.Text;

namespace Nox.CCK.Utils {
	public static class Hash {
		public static int CRC32(string s) {
			if (string.IsNullOrEmpty(s))
				return 0;

			Span<byte> stack  = stackalloc byte[MAX_STACK_BYTES];
			var        bytes  = Utf8(s, stack, out var rented);
			try {
				return CRC32(bytes);
			} finally {
				if (rented != null)
					ArrayPool<byte>.Shared.Return(rented);
			}
		}

		// The CRC tables are built once: they used to be rebuilt (256 iterations + a 1 KB / 2 KB
		// allocation) on every call, and CRC32 is called for every log line that carries a tag.
		private static readonly uint[] Crc32Table = CreateCrc32Table();
		private static readonly ulong[] Crc64Table = CreateCrc64Table();

		private static uint[] CreateCrc32Table() {
			unchecked {
				const uint polynomial = 0xEDB88320;
				var        table      = new uint[256];
				for (uint i = 0; i < table.Length; i++) {
					var crc = i;
					for (var j = 8; j > 0; j--)
						if ((crc & 1) == 1) {
							crc = (crc >> 1) ^ polynomial;
						} else crc >>= 1;

					table[i] = crc;
				}

				return table;
			}
		}

		private static ulong[] CreateCrc64Table() {
			unchecked {
				const ulong polynomial = 0xC96C5795D7870F42;
				var         table      = new ulong[256];
				for (ulong i = 0; i < (ulong)table.Length; i++) {
					var crc = i;
					for (var j = 8; j > 0; j--)
						if ((crc & 1) == 1) {
							crc = (crc >> 1) ^ polynomial;
						} else crc >>= 1;

					table[i] = crc;
				}

				return table;
			}
		}

		public static int CRC32(byte[] data)
			=> CRC32((ReadOnlySpan<byte>)data);

		public static int CRC32(ReadOnlySpan<byte> data) {
			unchecked {
				var table = Crc32Table;
				var hash  = 0xFFFFFFFF;
				for (var i = 0; i < data.Length; i++) {
					var index = (byte)((hash & 0xFF) ^ data[i]);
					hash = (hash >> 8) ^ table[index];
				}

				return (int)(hash ^ 0xFFFFFFFF);
			}
		}

		public static long CRC64(string s) {
			if (string.IsNullOrEmpty(s))
				return 0;

			Span<byte> stack  = stackalloc byte[MAX_STACK_BYTES];
			var        bytes  = Utf8(s, stack, out var rented);
			try {
				return CRC64(bytes);
			} finally {
				if (rented != null)
					ArrayPool<byte>.Shared.Return(rented);
			}
		}

		public static long CRC64(byte[] data)
			=> CRC64((ReadOnlySpan<byte>)data);

		public static long CRC64(ReadOnlySpan<byte> data) {
			unchecked {
				var table = Crc64Table;
				var hash  = 0xFFFFFFFFFFFFFFFF;
				for (var i = 0; i < data.Length; i++) {
					var index = (byte)((hash & 0xFF) ^ data[i]);
					hash = (hash >> 8) ^ table[index];
				}

				return (long)(hash ^ 0xFFFFFFFFFFFFFFFF);
			}
		}

		/// <summary>Longueur maximale encodée sur la pile ; au-delà, un buffer du pool est loué.</summary>
		private const int MAX_STACK_BYTES = 256;

		/// <summary>
		/// Encode <paramref name="s"/> en UTF-8 dans <paramref name="stack"/> ou, au-delà de sa taille, dans un
		/// buffer loué au pool (rendu par l'appelant via <paramref name="rented"/>).
		/// </summary>
		private static ReadOnlySpan<byte> Utf8(string s, Span<byte> stack, out byte[] rented) {
			rented = null;

			var length = Encoding.UTF8.GetByteCount(s);
			if (length <= stack.Length) {
				Encoding.UTF8.GetBytes(s.AsSpan(), stack);
				return stack.Slice(0, length);
			}

			rented = ArrayPool<byte>.Shared.Rent(length);
			Encoding.UTF8.GetBytes(s.AsSpan(), rented);
			return new ReadOnlySpan<byte>(rented, 0, length);
		}
	}
}
