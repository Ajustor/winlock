package fr.ajustor.winlock.domain

private const val MAX_LENGTH = 64

/** Turns [raw] into a name the PC accepts: 1 to 64 UTF-16 units, not blank, no control character. */
fun phoneName(raw: String?, fallback: String): String {
    val printable = buildString {
        raw.orEmpty().forEachIndexed { index, char ->
            if (!char.isISOControl() && !raw.orEmpty().isLoneSurrogate(index)) append(char)
        }
    }.trim()
    val cut = printable.take(MAX_LENGTH)
    // Never keep half of an emoji.
    val whole = if (cut.lastOrNull()?.isHighSurrogate() == true) cut.dropLast(1) else cut
    return whole.trim().ifEmpty { fallback }
}

private fun String.isLoneSurrogate(index: Int): Boolean = when {
    this[index].isHighSurrogate() -> getOrNull(index + 1)?.isLowSurrogate() != true
    this[index].isLowSurrogate() -> getOrNull(index - 1)?.isHighSurrogate() != true
    else -> false
}
