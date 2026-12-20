package tr.omnex.deck

import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.io.InputStream
import java.net.URL
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.X509Certificate
import javax.net.ssl.HttpsURLConnection
import javax.net.ssl.SSLContext
import javax.net.ssl.TrustManager
import javax.net.ssl.X509TrustManager

class Api(val address: String, private val pin: String = "", private val token: String = "") {
    init {
        val parts = address.split(":")
        require(parts.size == 2 && parts[1].toIntOrNull() in 1..65535) { "Adres örneği: 192.168.1.10:47831" }
        val bytes = parts[0].split(".").map { it.toIntOrNull() }
        require(bytes.size == 4 && bytes.all { it != null && it in 0..255 }) { "Bilgisayarın IPv4 adresini girin." }
        require(parts[0] == "127.0.0.1") { "Bu sürüm yalnızca USB bağlantısını destekler." }
    }

    /**
     * Non-secret key for per-computer caches. Derived from the pinned certificate fingerprint, so a different
     * computer (or a re-paired one with a new certificate) never reads another computer's cached workspace.
     */
    val hostKey: String
        get() = MessageDigest.getInstance("SHA-256").digest(pin.uppercase().toByteArray(Charsets.US_ASCII))
            .take(12).joinToString("") { "%02x".format(it.toInt() and 255) }

    fun fingerprint(): String {
        var observed = ""
        val connection = connection("/", "") { observed = digest(it) }
        try { connection.connect(); require(observed.isNotEmpty()) { "Sertifika alınamadı." }; return observed }
        finally { connection.disconnect() }
    }

    /**
     * Performs one pinned, authenticated request. The response body is read with a hard size bound; error bodies
     * are decoded defensively ({error:"…"}, {error:{message:"…"}} or {message:"…"}) and never trusted for length.
     */
    fun request(path: String, body: JSONObject? = null, requestId: String? = null, maxBytes: Int = MAX_RESPONSE_BYTES): String {
        require(pin.matches(Regex("[A-Fa-f0-9]{64}"))) { "Önce bilgisayarın kimliğini doğrulayın." }
        val connection = connection(path, pin)
        connection.readTimeout = readTimeoutFor(path)
        try {
            if (token.isNotEmpty()) connection.setRequestProperty("Authorization", "Bearer $token")
            if (requestId != null) connection.setRequestProperty("X-Request-Id", requestId)
            if (body != null) {
                connection.requestMethod = "POST"
                connection.doOutput = true
                connection.setRequestProperty("Content-Type", "application/json; charset=utf-8")
                val data = body.toString().toByteArray(Charsets.UTF_8)
                connection.setFixedLengthStreamingMode(data.size)
                connection.outputStream.use { it.write(data) }
            }
            val status = connection.responseCode
            if (status !in 200..299) {
                val hostMessage = try { connection.errorStream?.use { decodeError(readBounded(it, MAX_ERROR_BYTES)) } } catch (_: Exception) { null }
                throw failure(path, status, hostMessage)
            }
            val declared = connection.contentLength
            if (declared > maxBytes) throw IOException("Bilgisayar yanıtı çok büyük.")
            return connection.inputStream.use { readBounded(it, maxBytes) }
        } finally { connection.disconnect() }
    }

    private fun readTimeoutFor(path: String): Int = when {
        path == "/v1/actions/memoryClean" || path == "/v2/system/memoryClean" -> 60000
        // A tile can be a sequence (≤30 s of delays) or a memory cleanup; the outcome is unknown on timeout.
        path.startsWith("/v2/execute/") -> 60000
        path.startsWith("/v2/system/") -> 10000
        path.startsWith("/v2/workspace") || path == "/v2/catalog" -> 15000
        path.startsWith("/v2/icon/") -> 8000
        else -> 3500
    }

    private fun failure(path: String, status: Int, hostMessage: String?): ApiError {
        val v2 = path.startsWith("/v2/")
        val workspace = path.startsWith("/v2/workspace")
        val conflict = status == 409 && workspace
        val duplicate = status == 409 && !workspace
        val message = when {
            status == 401 -> "Eşleştirme geçersiz. Yeniden eşleştirin."
            status == 403 -> "Kod yanlış, süresi dolmuş veya eşleştirme kapalı."
            conflict -> hostMessage ?: "Profil başka bir ekranda değişti. Güncel sürümü yükleyip tekrar deneyin."
            !v2 -> when (status) {
                404 -> "Bu buton bilgisayarda yapılandırılmamış."
                409 -> "Tekrarlanan komut reddedildi."
                429 -> "Temizleme için 30 saniye bekleyip tekrar deneyin."
                else -> "Bilgisayar yanıtı: $status"
            }
            status == 404 -> hostMessage ?: when {
                path.startsWith("/v2/execute/") -> "Bu tuş bilgisayarda kayıtlı değil; profil yenileniyor."
                path.startsWith("/v2/icon/") -> "Simge bulunamadı."
                else -> "Windows uygulaması bu özelliği desteklemiyor. Windows'ta Omnex Deck'i güncelleyin."
            }
            status == 409 -> hostMessage ?: "Tekrarlanan komut reddedildi."
            status == 429 -> hostMessage ?: "Bilgisayar meşgul veya bekleme süresi dolmadı. Biraz sonra tekrar deneyin."
            status == 400 -> hostMessage ?: "Bilgisayar isteği geçersiz buldu."
            status == 413 -> "İstek bilgisayarın sınırını aşıyor. Windows uygulamasını güncelleyin."
            else -> hostMessage ?: "Bilgisayar yanıtı: $status"
        }
        return ApiError(status, message, conflict, duplicate, hostMessage)
    }

    private fun connection(path: String, expectedPin: String, inspect: ((X509Certificate) -> Unit)? = null): HttpsURLConnection {
        val manager = object : X509TrustManager {
            override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
            override fun checkClientTrusted(chain: Array<X509Certificate>, authType: String) { throw java.security.cert.CertificateException("Not supported") }
            override fun checkServerTrusted(chain: Array<X509Certificate>, authType: String) {
                if (chain.isEmpty()) throw java.security.cert.CertificateException("Sertifika eksik.")
                chain[0].checkValidity()
                if (inspect != null) inspect(chain[0])
                else if (!MessageDigest.isEqual(digest(chain[0]).toByteArray(), expectedPin.uppercase().toByteArray())) {
                    throw java.security.cert.CertificateException("Bilgisayar kimliği değişmiş. Yeniden eşleştirin.")
                }
            }
        }
        val ssl = SSLContext.getInstance("TLSv1.2").apply { init(null, arrayOf<TrustManager>(manager), SecureRandom()) }
        return (URL("https://$address$path").openConnection() as HttpsURLConnection).apply {
            sslSocketFactory = ssl.socketFactory
            // A locally generated certificate is authenticated by its exact SHA-256 pin, not public DNS.
            hostnameVerifier = javax.net.ssl.HostnameVerifier { _, _ -> true }
            connectTimeout = 3500
            readTimeout = 3500
            instanceFollowRedirects = false
            useCaches = false
        }
    }

    private fun digest(certificate: X509Certificate): String = MessageDigest.getInstance("SHA-256").digest(certificate.encoded).joinToString("") { "%02X".format(it.toInt() and 255) }

    companion object {
        const val MAX_RESPONSE_BYTES = 2 * 1024 * 1024
        private const val MAX_ERROR_BYTES = 16 * 1024

        internal fun readBounded(input: InputStream, maxBytes: Int): String {
            val output = ByteArrayOutputStream()
            val buffer = ByteArray(8192)
            var total = 0
            while (true) {
                val count = input.read(buffer)
                if (count < 0) break
                total += count
                if (total > maxBytes) throw IOException("Bilgisayar yanıtı çok büyük.")
                output.write(buffer, 0, count)
            }
            return String(output.toByteArray(), Charsets.UTF_8)
        }

        /** Extracts a short, printable host message; anything unexpected yields null so a local message is used. */
        internal fun decodeError(text: String): String? {
            val json = try { JSONObject(text) } catch (_: Exception) { return null }
            val raw = when (val error = json.opt("error")) {
                is String -> error
                is JSONObject -> error.opt("message") as? String
                else -> json.opt("message") as? String
            } ?: return null
            val clean = raw.filter { !Character.isISOControl(it) }.trim()
            return clean.take(240).ifBlank { null }
        }
    }
}

/**
 * [conflict] is a workspace revision conflict (reload, never blind retry); [duplicate] is the replay guard
 * rejecting a repeated command request id.
 */
class ApiError(
    val status: Int,
    message: String,
    val conflict: Boolean = false,
    val duplicate: Boolean = false,
    val hostMessage: String? = null
) : Exception(message)
