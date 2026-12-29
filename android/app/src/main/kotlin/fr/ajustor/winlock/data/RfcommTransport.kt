package fr.ajustor.winlock.data

import android.Manifest
import android.annotation.SuppressLint
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothClass
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothSocket
import android.content.Context
import android.content.pm.PackageManager
import fr.ajustor.winlock.domain.BondedDevice
import fr.ajustor.winlock.domain.Failure
import fr.ajustor.winlock.domain.MessageFraming
import fr.ajustor.winlock.domain.PcConnection
import fr.ajustor.winlock.domain.PcTransport
import fr.ajustor.winlock.domain.WinLockException
import java.io.IOException
import java.util.UUID
import kotlin.time.Duration
import kotlin.time.Duration.Companion.seconds
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.asExecutor
import kotlinx.coroutines.withContext

private val SERVICE_UUID: UUID = UUID.fromString("7c1f0b5e-3a64-4d0e-9b57-52a1c8e6d94f")
private val CONNECT_TIMEOUT = 10.seconds
private val SEND_TIMEOUT = 5.seconds

/** Encrypted and authenticated RFCOMM connection to a device bonded in the Android settings. */
// Every call is inside guarded(), which handles the SecurityException; lint does not see through it.
@SuppressLint("MissingPermission")
class RfcommTransport(private val context: Context) : PcTransport {
    private val adapter: BluetoothAdapter? = context.getSystemService(BluetoothManager::class.java)?.adapter

    override fun checkReady() {
        readyAdapter()
    }

    override suspend fun bondedDevices(): List<BondedDevice> = withContext(Dispatchers.IO) {
        val adapter = readyAdapter()
        guarded(Failure.BLUETOOTH_OFF) {
            adapter.bondedDevices.orEmpty()
                .map { device ->
                    BondedDevice(
                        address = device.address,
                        name = device.name?.takeIf(String::isNotBlank) ?: device.address,
                        isComputer = device.bluetoothClass?.majorDeviceClass == BluetoothClass.Device.Major.COMPUTER,
                    )
                }
                .sortedWith(compareByDescending(BondedDevice::isComputer).thenBy(String.CASE_INSENSITIVE_ORDER) { it.name })
        }
    }

    override suspend fun connect(address: String): PcConnection {
        val socket = withContext(Dispatchers.IO) { createSocket(address) }
        val connection = RfcommConnection(socket)
        try {
            guarded(Failure.PC_UNREACHABLE) {
                blockingIo(Dispatchers.IO.asExecutor(), socket, CONNECT_TIMEOUT) { socket.connect() }
            } ?: throw WinLockException(Failure.PC_UNREACHABLE)
            return connection
        } catch (exception: Throwable) {
            // Cancellation included: a half-open socket would keep the PC busy.
            withContext(NonCancellable) { connection.close() }
            throw exception
        }
    }

    private fun createSocket(address: String): BluetoothSocket {
        val adapter = readyAdapter()
        return guarded(Failure.PC_UNREACHABLE) {
            val device = adapter.getRemoteDevice(address)
            // Connecting to an unknown device would open the Android pairing dialog.
            if (device.bondState != BluetoothDevice.BOND_BONDED) throw WinLockException(Failure.PC_NOT_BONDED)
            device.createRfcommSocketToServiceRecord(SERVICE_UUID)
        }
    }

    private fun readyAdapter(): BluetoothAdapter {
        val adapter = adapter ?: throw WinLockException(Failure.BLUETOOTH_UNSUPPORTED)
        val permission = context.checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT)
        if (permission != PackageManager.PERMISSION_GRANTED) {
            throw WinLockException(Failure.BLUETOOTH_PERMISSION_MISSING)
        }
        if (!adapter.isEnabled) throw WinLockException(Failure.BLUETOOTH_OFF)
        return adapter
    }

    /** Maps the exceptions of Android; [ioFailure] unless Bluetooth was turned off in the meantime. */
    private inline fun <T> guarded(ioFailure: Failure, block: () -> T): T = try {
        block()
    } catch (exception: SecurityException) {
        throw WinLockException(Failure.BLUETOOTH_PERMISSION_MISSING, exception)
    } catch (exception: IOException) {
        throw WinLockException(if (adapter?.isEnabled == true) ioFailure else Failure.BLUETOOTH_OFF, exception)
    }

    private inner class RfcommConnection(private val socket: BluetoothSocket) : PcConnection {
        override suspend fun receive(timeout: Duration): ByteArray =
            transfer(timeout) { MessageFraming.read(socket.inputStream) }

        override suspend fun send(body: ByteArray) {
            transfer(SEND_TIMEOUT) { MessageFraming.write(socket.outputStream, body) }
        }

        override suspend fun close() = withContext(Dispatchers.IO) { socket.closeQuietly() }

        private suspend fun <T : Any> transfer(timeout: Duration, block: () -> T): T =
            guarded(Failure.CONNECTION_LOST) {
                blockingIo(Dispatchers.IO.asExecutor(), socket, timeout, block)
            } ?: throw WinLockException(Failure.PC_TIMEOUT)
    }
}
