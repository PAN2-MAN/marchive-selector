using System;
internal static class ScrollAnchor {
    public static int Find(int count,int highestMoved,Func<int,bool> unavailable){
        for(int i=highestMoved-1;i>=0;i--)if(!unavailable(i))return i;
        for(int i=highestMoved+1;i<count;i++)if(!unavailable(i))return i;
        return -1;
    }
}
