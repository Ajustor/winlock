package fr.ajustor.winlock.domain

import org.junit.Assert.assertEquals
import org.junit.Test

class PhoneNameTest {
    @Test
    fun `always a name the PC accepts`() {
        val cases = mapOf(
            "Téléphone d’Ana" to "Téléphone d’Ana",
            "  Pixel\u0000 \n9\u0085 " to "Pixel 9",
            "" to "fallback",
            " \t " to "fallback",
            "x".repeat(65) to "x".repeat(64),
            "x".repeat(63) + "\uD83D\uDE00" to "x".repeat(63),
            "x".repeat(62) + "\uD83D\uDE00" to "x".repeat(62) + "\uD83D\uDE00",
            "a\uD83Db\uDE00" to "ab",
        )
        for ((raw, expected) in cases) assertEquals(expected, phoneName(raw, "fallback"))
        assertEquals("fallback", phoneName(null, "fallback"))
    }
}
