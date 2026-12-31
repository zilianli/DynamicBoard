// Shared cs2/modding boundary for SSR and browser fixtures. The installed
// registry throws on a missing module/export; the hook owns one controller.
module.exports=function scrollModding(React,missing=false){
  function useScrollController(){
    return React.useMemo(()=>({
      container:null,
      scrollTo(x,y){this.container?.scrollTo(x,y);}
    }),[]);
  }
  return {getModule(path,name){
    if(missing||path!=="game-ui/common/hooks/use-scroll-controller.tsx"||name!=="useScrollController")
      throw new Error("Module "+path+"@"+name+" was not found.");
    return useScrollController;
  }};
};
