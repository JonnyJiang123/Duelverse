package com.duelverse.saf;

import android.app.Activity;
import android.content.ComponentCallbacks2;
import android.content.res.Configuration;
import android.util.Log;

import java.lang.reflect.Method;

/**
 * Forwards Android trim-memory pressure to the Unity gameplay process. Unity's
 * scripting OnLowMemory callback is not raised for every onTrimMemory level on
 * modern Android, so the app registers a ComponentCallbacks2 listener and
 * releases idle audio/particles itself.
 */
public final class TrimBridge {
    private static final String TAG = "DuelverseTrimBridge";
    private static ComponentCallbacks2 callbacks;
    private static String targetName;

    private TrimBridge() {
    }

    public static void install(final Activity activity, final String target) {
        targetName = target;
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                if (callbacks != null) return;
                callbacks = new ComponentCallbacks2() {
                    @Override
                    public void onTrimMemory(int level) {
                        Log.i(TAG, "onTrimMemory level=" + level);
                        send(level);
                    }

                    @Override
                    public void onLowMemory() {
                        Log.i(TAG, "onLowMemory");
                        send(80);
                    }

                    @Override
                    public void onConfigurationChanged(Configuration newConfig) {
                    }
                };
                activity.getApplication().registerComponentCallbacks(callbacks);
            }
        });
    }

    public static void uninstall(final Activity activity) {
        if (activity == null) {
            callbacks = null;
            targetName = null;
            return;
        }
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                if (callbacks != null) {
                    try {
                        activity.getApplication().unregisterComponentCallbacks(callbacks);
                    } catch (Exception exception) {
                        Log.w(TAG, "unregister failed", exception);
                    }
                }
                callbacks = null;
                targetName = null;
            }
        });
    }

    private static void send(int level) {
        String target = targetName;
        if (target == null || target.length() == 0) return;
        try {
            Class<?> player = Class.forName("com.unity3d.player.UnityPlayer");
            Method send = player.getMethod("UnitySendMessage", String.class, String.class, String.class);
            send.invoke(null, target, "OnAndroidTrimMemory", Integer.toString(level));
        } catch (Exception exception) {
            Log.e(TAG, "UnitySendMessage failed", exception);
        }
    }
}
