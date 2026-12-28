package com.patidesk.app

import android.accessibilityservice.AccessibilityService
import android.content.Intent
import android.util.Log
import android.view.accessibility.AccessibilityEvent
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/**
 * Optional trusted overlay host for Android 12+ / Samsung One UI.
 *
 * Android 12+ clamps untrusted TYPE_APPLICATION_OVERLAY + FLAG_NOT_TOUCHABLE
 * windows to ~80% opacity (`maximumObscuringOpacityForTouch = 0.80`).
 * A window created with TYPE_ACCESSIBILITY_OVERLAY via this service is trusted
 * by the compositor and renders at true 100% opacity while keeping touches
 * passing straight through to underlying apps.
 *
 * Privacy: `canRetrieveWindowContent="false"`, `canPerformGestures="false"`,
 * and `onAccessibilityEvent` is a strict no-op — zero screen reading.
 */
class PatiAccessibilityService : AccessibilityService() {
    companion object {
        private const val TAG = "PatiDesk.A11y"

        @Volatile
        var instance: PatiAccessibilityService? = null
            private set

        private val _isActive = MutableStateFlow(false)
        val isActive: StateFlow<Boolean> = _isActive.asStateFlow()
    }

    override fun onServiceConnected() {
        super.onServiceConnected()
        instance = this
        _isActive.value = true
        Log.i(TAG, "Tam Net Mod (TYPE_ACCESSIBILITY_OVERLAY) connected hash=${hashCode()}")
        notifyOverlayService()
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent?) {
        // Strict no-op: PatiDesk never reads screen content or user events.
    }

    override fun onInterrupt() {
        // No-op.
    }

    override fun onUnbind(intent: Intent?): Boolean {
        Log.i(TAG, "Tam Net Mod disconnected; falling back to standard overlay")
        if (instance === this) {
            instance = null
            _isActive.value = false
            notifyOverlayService()
        }
        return super.onUnbind(intent)
    }

    override fun onDestroy() {
        if (instance === this) {
            instance = null
            _isActive.value = false
            notifyOverlayService()
        }
        super.onDestroy()
    }

    private fun notifyOverlayService() {
        if (!PatiStore.config.value.overlayRunning) return
        try {
            startService(
                Intent(this, CatOverlayService::class.java).apply {
                    action = CatOverlayService.ACTION_REFRESH_LAYER
                }
            )
        } catch (t: Throwable) {
            Log.w(TAG, "Failed to notify CatOverlayService: ${t.message}")
        }
    }
}
