// Velora for Android - ClosedService.java: the only way Android tells an app "you were swiped away from the recent apps". It does
// nothing but that: no work in the background, no notification. Android may stop it a while after the app is left; then the
// laptop's own auto-lock time does the locking.
package app.velora.phone;

import android.app.Service;
import android.content.Intent;
import android.os.IBinder;

public final class ClosedService extends Service {
    static Runnable onClosed;                 // set by MainActivity: tell the laptop

    @Override public IBinder onBind(Intent i) { return null; }
    @Override public int onStartCommand(Intent i, int flags, int id) { return START_NOT_STICKY; }

    @Override
    public void onTaskRemoved(Intent root) {
        if (onClosed != null) onClosed.run();
        stopSelf();
    }
}
