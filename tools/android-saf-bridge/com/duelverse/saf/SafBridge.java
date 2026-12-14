package com.duelverse.saf;

import android.app.Activity;
import android.app.Fragment;
import android.app.FragmentManager;
import android.content.ContentResolver;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.provider.OpenableColumns;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.lang.reflect.Method;
import java.util.UUID;

/**
 * Tiny SAF bridge. A retained headless fragment receives onActivityResult and
 * forwards the content URI to Unity without requiring a custom PlayerActivity.
 */
public final class SafBridge {
    private static final String TAG = "DuelverseSafBridge";
    private static final int OPEN_ZIP_REQUEST = 0x4456;

    private SafBridge() {
    }

    public static void openZip(final Activity activity, final String gameObject, final String callback) {
        // Unity calls this from its game thread; Fragment transactions and
        // startActivityForResult must run on the Activity's UI thread.
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                FragmentManager manager = activity.getFragmentManager();
                ResultFragment fragment = (ResultFragment) manager.findFragmentByTag(TAG);
                if (fragment == null || !fragment.isAdded()) {
                    if (fragment != null) {
                        manager.beginTransaction().remove(fragment).commitNowAllowingStateLoss();
                    }
                    fragment = new ResultFragment();
                    // commitNow attaches the retained fragment before
                    // startActivityForResult so its onActivityResult receives the URI.
                    manager.beginTransaction().add(fragment, TAG).commitNowAllowingStateLoss();
                }
                fragment.gameObject = gameObject;
                fragment.callback = callback;
                Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
                intent.addCategory(Intent.CATEGORY_OPENABLE);
                intent.setType("application/zip");
                intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                fragment.startActivityForResult(intent, OPEN_ZIP_REQUEST);
            }
        });
    }

    public static String copyToCache(Activity activity, String uriText, String preferredName) throws Exception {
        Uri uri = Uri.parse(uriText);
        String name = preferredName;
        if (name == null || name.length() == 0) name = queryDisplayName(activity, uri);
        if (name == null || name.length() == 0) name = "import.zip";
        name = new File(name).getName().replaceAll("[^A-Za-z0-9._-]", "_");
        File target = new File(activity.getCacheDir(), "saf_" + UUID.randomUUID().toString().replace("-", "") + "_" + name);
        ContentResolver resolver = activity.getContentResolver();
        try (InputStream input = resolver.openInputStream(uri);
             FileOutputStream output = new FileOutputStream(target)) {
            if (input == null) throw new IllegalStateException("Cannot open SAF stream.");
            byte[] buffer = new byte[64 * 1024];
            int read;
            while ((read = input.read(buffer)) > 0) output.write(buffer, 0, read);
        }
        return target.getAbsolutePath();
    }

    private static String queryDisplayName(Activity activity, Uri uri) {
        try (Cursor cursor = activity.getContentResolver()
                .query(uri, new String[]{OpenableColumns.DISPLAY_NAME}, null, null, null)) {
            if (cursor != null && cursor.moveToFirst()) {
                int index = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME);
                if (index >= 0) return cursor.getString(index);
            }
        } catch (Exception ignored) {
        }
        return "";
    }

    private static void send(String gameObject, String callback, String value) {
        try {
            Class<?> player = Class.forName("com.unity3d.player.UnityPlayer");
            Method send = player.getMethod("UnitySendMessage", String.class, String.class, String.class);
            send.invoke(null, gameObject, callback, value);
        } catch (Exception exception) {
            android.util.Log.e(TAG, "UnitySendMessage failed", exception);
        }
    }

    public static final class ResultFragment extends Fragment {
        String gameObject;
        String callback;

        @Override
        public void onCreate(Bundle state) {
            super.onCreate(state);
            setRetainInstance(true);
        }

        @Override
        public void onActivityResult(int requestCode, int resultCode, Intent data) {
            if (requestCode == OPEN_ZIP_REQUEST) {
                Uri uri = resultCode == Activity.RESULT_OK && data != null ? data.getData() : null;
                android.util.Log.i(TAG, "onActivityResult resultCode=" + resultCode +
                    " uri=" + (uri == null ? "null" : uri.toString()));
                send(gameObject, callback, uri == null ? "" : uri.toString());
            }
            super.onActivityResult(requestCode, resultCode, data);
        }
    }
}
