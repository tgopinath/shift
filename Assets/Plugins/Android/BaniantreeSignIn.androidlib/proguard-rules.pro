# Unity calls these through JNI by name (AndroidJavaClass / AndroidJavaProxy): keep them through R8.
-keep class com.baniantree.signin.UnityBridge { *; }
-keep interface com.baniantree.signin.UnityBridge$TokenCallback { *; }
-keep class com.baniantree.signin.GoogleSignIn { *; }
